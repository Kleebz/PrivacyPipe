using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PrivacyPipe.Application.Agents;
using PrivacyPipe.Application.Brokers;
using PrivacyPipe.Application.Browser;
using PrivacyPipe.Application.Discovery;
using PrivacyPipe.Application.Mail;
using PrivacyPipe.Application.Maintenance;
using PrivacyPipe.Domain.Brokers;
using PrivacyPipe.Domain.Profiles;
using PrivacyPipe.Infrastructure.Agents;
using PrivacyPipe.Infrastructure.Brokers;
using PrivacyPipe.Infrastructure.Browser;
using PrivacyPipe.Infrastructure.Discovery;
using PrivacyPipe.Infrastructure.Mail.Outlook;
using PrivacyPipe.Infrastructure.Outbox;
using PrivacyPipe.Infrastructure.Persistence;
using PrivacyPipe.Infrastructure.Profiles;
using PrivacyPipe.Infrastructure.Workflows;

namespace PrivacyPipe.Infrastructure.Maintenance;

/// <summary>Read-only local aggregation. No provider call, external issue lookup, report upload, or code changes.</summary>
public sealed class MaintenanceReportService(PrivacyPipeDbContext db, TimeProvider clock, KnownIssueCatalog? issues = null)
{
    private const int GroupLimit = 1000;

    public async Task<MaintenanceReport> GenerateAsync(OperatorId owner, int lookbackDays, CancellationToken ct)
    {
        if (owner.IsEmpty || lookbackDays is < 1 or > 90) throw new ArgumentException("Invalid bounded maintenance period.");
        var now = clock.GetUtcNow();
        var since = now.AddDays(-lookbackDays);
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct);
        var active = db.Set<ProfileRow>().Where(p => p.OwnerId == owner.Value && p.RevokedAt == null);
        var discovery = await db.Set<DiscoveryRunRow>().AsNoTracking()
            .Where(row => row.OwnerId == owner.Value && row.CompletedAt >= since && row.CompletedAt <= now &&
                row.Status != DiscoveryRunStatus.Findings && row.Status != DiscoveryRunStatus.Ambiguous &&
                row.Status != DiscoveryRunStatus.NoMatchingCandidate && row.Status != DiscoveryRunStatus.NoRecord &&
                active.Any(p => p.Id == row.ProfileId && p.Version == row.ProfileVersion && (p.Scope & ProfileScope.Discovery) != 0))
            .GroupBy(row => new { row.SiteId, row.Status, row.Failure })
            .Select(group => new
            {
                group.Key.SiteId,
                group.Key.Status,
                group.Key.Failure,
                Count = group.Count(),
                First = group.Min(row => row.CompletedAt),
                Last = group.Max(row => row.CompletedAt)
            })
            .OrderBy(group => group.SiteId).ThenBy(group => group.Status).ThenBy(group => group.Failure)
            .Take(GroupLimit + 1).ToListAsync(ct);

        var browser = await (from task in db.Set<BrowserTaskRow>().AsNoTracking()
                             join plan in db.Set<SyntheticPlanRow>().AsNoTracking() on task.AttemptId equals plan.AttemptId
                             where task.OwnerId == owner.Value && task.LastOutcomeAt >= since && task.LastOutcomeAt <= now &&
                                 (task.State == BrowserTaskState.Retryable || task.State == BrowserTaskState.ReviewRequired ||
                                  task.State == BrowserTaskState.AlternativeOffered || task.State == BrowserTaskState.NavigationDenied) &&
                                 active.Any(p => p.Id == task.ProfileId && p.Version == task.ProfileVersion &&
                                     (p.Scope & ProfileScope.Removal) != 0)
                             group task by new { plan.SiteId, task.State } into g
                             orderby g.Key.SiteId, g.Key.State
                             select new
                             {
                                 g.Key.SiteId,
                                 g.Key.State,
                                 Count = g.Count(),
                                 First = g.Min(row => row.LastOutcomeAt!.Value),
                                 Last = g.Max(row => row.LastOutcomeAt!.Value)
                             })
            .Take(GroupLimit + 1).ToListAsync(ct);

        var replies = await (from incoming in db.Set<IncomingFixtureRow>().AsNoTracking()
                             join intent in db.Set<ActionIntentRow>().AsNoTracking() on incoming.ActionId equals (Guid?)intent.Id
                             join plan in db.Set<SyntheticPlanRow>().AsNoTracking() on intent.AttemptId equals plan.AttemptId
                             where intent.OwnerId == owner.Value && incoming.RecordedAt >= since && incoming.RecordedAt <= now &&
                                 incoming.Disposition == IncomingFixtureDisposition.ReviewNeeded &&
                                 active.Any(p => p.Id == intent.ProfileId && p.Version == plan.ProfileVersion &&
                                     (p.Scope & ProfileScope.Removal) != 0)
                             group incoming by plan.SiteId into g
                             orderby g.Key
                             select new
                             {
                                 SiteId = g.Key,
                                 Count = g.Count(),
                                 First = g.Min(row => row.RecordedAt),
                                 Last = g.Max(row => row.RecordedAt)
                             })
            .Take(GroupLimit + 1).ToListAsync(ct);

        bool truncated = discovery.Count > GroupLimit || browser.Count > GroupLimit || replies.Count > GroupLimit;
        List<Sample> samples = [];
        samples.AddRange(discovery.Take(GroupLimit).Select(row => new Sample(row.SiteId, Classify(row.Status, row.Failure), row.Count, row.First, row.Last)));
        samples.AddRange(browser.Take(GroupLimit).Select(row => new Sample(row.SiteId, row.State switch
        {
            BrowserTaskState.Retryable => MaintenanceCategory.Transient,
            BrowserTaskState.ReviewRequired or BrowserTaskState.AlternativeOffered => MaintenanceCategory.AccessRestricted,
            _ => MaintenanceCategory.ChangedProcedure
        }, row.Count, row.First, row.Last)));
        samples.AddRange(replies.Take(GroupLimit).Select(row => new Sample(row.SiteId, MaintenanceCategory.Unknown, row.Count, row.First, row.Last)));
        var siteIds = samples.Select(sample => sample.Site).Distinct().ToArray();
        var documents = await db.Set<BrokerSiteRow>().AsNoTracking().Where(site => siteIds.Contains(site.Id))
            .Select(site => site.Document).ToListAsync(ct);
        var sites = documents.Select(document => JsonSerializer.Deserialize<BrokerSite>(document)!).Where(site =>
            site.RelationshipEvidence.Kind == RegistrySourceKind.FictionalFixture).ToDictionary(site => site.Id.Value);

        // Existing bounded advisory results only. Generating a report never runs an agent.
        var suggestions = await (from usage in db.Set<AgentUsageRow>().AsNoTracking()
                                 join plan in db.Set<SyntheticPlanRow>().AsNoTracking() on usage.AttemptId equals plan.AttemptId
                                 where usage.OwnerId == owner.Value && usage.Status == AgentAnalysisStatus.Advisory &&
                                     usage.Kind == AgentAnalysisKind.ProcedureReview && usage.RequestedAt >= since && usage.RequestedAt <= now &&
                                     siteIds.Contains(plan.SiteId) && active.Any(p => p.Id == usage.ProfileId && p.Version == usage.ProfileVersion &&
                                         (p.Scope & ProfileScope.Removal) != 0)
                                 orderby usage.RequestedAt descending, usage.Id
                                 select new { plan.SiteId, usage.Recommendation, usage.Reason })
            .Take(GroupLimit).ToListAsync(ct);

        MaintenanceFingerprint Key(string site, MaintenanceCategory category)
        {
            var metadata = sites[site];
            return new(metadata.OrganizationId, metadata.AdapterKey, metadata.AdapterVersion, category);
        }
        var catalog = issues ?? new KnownIssueCatalog();
        var groups = samples.Where(s => sites.ContainsKey(s.Site)).GroupBy(s => Key(s.Site, s.Category))
            .Select(group =>
            {
                var known = catalog.Find(group.Key);
                var suggestion = known is null && group.Key.Category == MaintenanceCategory.ChangedProcedure
                    ? suggestions.FirstOrDefault(s => sites.ContainsKey(s.SiteId) && Key(s.SiteId, group.Key.Category) == group.Key)
                    : null;
                AgentProposal? advisory = suggestion?.Recommendation is { } recommendation && suggestion.Reason is { } reason
                    ? new(recommendation, reason) : null;
                return new MaintenanceGroup(group.Key, group.Sum(s => s.Count),
                    DateOnly.FromDateTime(group.Min(s => s.First).UtcDateTime), DateOnly.FromDateTime(group.Max(s => s.Last).UtcDateTime),
                    known, advisory);
            }).OrderByDescending(group => group.Occurrences).ThenBy(group => group.Fingerprint.Key, StringComparer.Ordinal).ToArray();
        return new(lookbackDays, groups.Take(100).ToArray(), truncated || groups.Length > 100);
    }

    private sealed record Sample(string Site, MaintenanceCategory Category, int Count, DateTimeOffset First, DateTimeOffset Last);

    private static MaintenanceCategory Classify(DiscoveryRunStatus status, AdapterFailure failure) => failure switch
    {
        AdapterFailure.ChangedProcedure => MaintenanceCategory.ChangedProcedure,
        AdapterFailure.AccessRestricted or AdapterFailure.ManualReviewRequired => MaintenanceCategory.AccessRestricted,
        AdapterFailure.UnsupportedCapability or AdapterFailure.UnknownAdapterVersion or AdapterFailure.UnreviewedChannel =>
            MaintenanceCategory.KnownUnsupported,
        AdapterFailure.Unavailable => MaintenanceCategory.Transient,
        _ => status is DiscoveryRunStatus.RetryableFailure or DiscoveryRunStatus.TimedOut ? MaintenanceCategory.Transient :
            status == DiscoveryRunStatus.Unsupported ? MaintenanceCategory.KnownUnsupported : MaintenanceCategory.Unknown
    };
}
