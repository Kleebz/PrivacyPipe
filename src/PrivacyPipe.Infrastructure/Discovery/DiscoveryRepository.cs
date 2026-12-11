using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PrivacyPipe.Application.Brokers;
using PrivacyPipe.Application.Discovery;
using PrivacyPipe.Domain.Brokers;
using PrivacyPipe.Domain.Discovery;
using PrivacyPipe.Domain.Profiles;
using PrivacyPipe.Infrastructure.Audit;
using PrivacyPipe.Infrastructure.Persistence;
using PrivacyPipe.Infrastructure.Profiles;
using PrivacyPipe.Infrastructure.Protection;

namespace PrivacyPipe.Infrastructure.Discovery;

public sealed class DiscoveryRepository(PrivacyPipeDbContext context,
    AuthenticatedPayloadProtector protector, TimeProvider clock) : IDiscoveryRepository
{
    public async Task<DiscoveryRunSummary?> FindRunAsync(OperatorId owner, ProfileId profileId, BrokerSiteId siteId,
        Guid requestId, Guid profileVersion, CancellationToken ct)
    {
        var existing = await context.Set<DiscoveryRunRow>().AsNoTracking().SingleOrDefaultAsync(row =>
            row.OwnerId == owner.Value && row.ProfileId == profileId.Value && row.SiteId == siteId.Value &&
            row.RequestId == requestId &&
            context.Set<ProfileRow>().Any(profile => profile.OwnerId == owner.Value &&
                profile.Id == profileId.Value && profile.Version == profileVersion && profile.RevokedAt == null &&
                (profile.Scope & ProfileScope.Discovery) != 0), ct);
        if (existing is null)
        {
            return null;
        }

        return existing.ProfileVersion == profileVersion ? existing.Summary() : existing.Summary() with
        {
            Status = DiscoveryRunStatus.ProfileChanged,
            Failure = AdapterFailure.None,
            HighCount = 0,
            AmbiguousCount = 0,
        };
    }

    public async Task<DiscoveryRunSummary> SaveAsync(ProfileMetadata profile, DiscoveryRunSummary result,
        IReadOnlyList<DiscoveryFinding> findings, CancellationToken ct)
    {
        RegistryValidation.Slug(result.SiteId.Value);
        if (result.RequestId == Guid.Empty || result.ProfileId != profile.Id || !Enum.IsDefined(result.Status) ||
            !Enum.IsDefined(result.Failure) || findings.Count > 20 ||
            (result.Status == DiscoveryRunStatus.Findings ? result.HighCount < 1 :
                result.Status == DiscoveryRunStatus.Ambiguous ? result.HighCount != 0 || result.AmbiguousCount < 1 :
                findings.Count != 0) ||
            findings.Any(finding => finding.ObservationId == Guid.Empty ||
                finding.Outcome is not (MatchOutcome.High or MatchOutcome.Ambiguous) ||
                finding.Reasons.Count is < 1 or > 20 || finding.Reasons.Any(reason => !Enum.IsDefined(reason))) ||
            findings.Select(finding => finding.ObservationId).Distinct().Count() != findings.Count ||
            findings.Count(finding => finding.Outcome == MatchOutcome.High) != result.HighCount ||
            findings.Count(finding => finding.Outcome == MatchOutcome.Ambiguous) != result.AmbiguousCount)
        {
            throw new ArgumentException("Invalid scoped discovery result.");
        }

        await using var transaction = await context.Database.BeginTransactionAsync(ct);
        // Recheck current ownership, scope, revocation, and version under a row lock before any write.
        // The same lock serializes concurrent duplicate writes for this profile.
        var current = await context.Set<ProfileRow>().FromSqlInterpolated($"""
            SELECT * FROM privacypipe.profiles
            WHERE "OwnerId" = {profile.Owner.Value} AND "Id" = {profile.Id.Value} AND "RevokedAt" IS NULL
            FOR UPDATE
            """).AsNoTracking().SingleOrDefaultAsync(ct);

        if (current is null || (current.Scope & ProfileScope.Discovery) == 0)
        {
            return result with { Status = DiscoveryRunStatus.ProfileDenied, Failure = AdapterFailure.None, HighCount = 0, AmbiguousCount = 0 };
        }

        if (current.Version != profile.Version)
        {
            return result with { Status = DiscoveryRunStatus.ProfileChanged, Failure = AdapterFailure.None, HighCount = 0, AmbiguousCount = 0 };
        }

        var previousRun = await FindRunAsync(profile.Owner, profile.Id, result.SiteId, result.RequestId, profile.Version, ct);
        if (previousRun is not null)
        {
            return previousRun;
        }

        // Validate all immutable duplicate observations before staging any writes.
        var newFindings = new List<DiscoveryFinding>();
        foreach (var finding in findings)
        {
            var existing = await context.Set<DiscoveryObservationRow>().AsNoTracking().SingleOrDefaultAsync(row =>
                row.OwnerId == profile.Owner.Value && row.ProfileId == profile.Id.Value &&
                row.SiteId == result.SiteId.Value && row.ObservationId == finding.ObservationId &&
                row.ProfileVersion == profile.Version, ct);
            if (existing is null)
            {
                newFindings.Add(finding);
            }
            else if (!SameEvidence(profile, result.SiteId, finding, existing))
            {
                return result with { Status = DiscoveryRunStatus.ObservationConflict, HighCount = 0, AmbiguousCount = 0 };
            }
        }

        foreach (var finding in newFindings)
        {
            byte[] plaintext = JsonSerializer.SerializeToUtf8Bytes(finding);
            byte[] evidence;
            try
            {
                evidence = protector.ProtectDiscovery(profile.Owner, profile.Id, result.SiteId, finding.ObservationId, profile.Version, plaintext);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(plaintext);
            }

            context.Set<DiscoveryObservationRow>().Add(new DiscoveryObservationRow
            {
                OwnerId = profile.Owner.Value,
                ProfileId = profile.Id.Value,
                SiteId = result.SiteId.Value,
                ObservationId = finding.ObservationId,
                ProfileVersion = profile.Version,
                Outcome = finding.Outcome,
                ObservedAt = finding.ObservedAt,
                SourceAsOf = finding.SourceAsOf,
                ProtectedEvidence = evidence,
            });
            AccessAudit.Add(context, clock, profile.Owner, profile.Id, finding.ObservationId,
                AccessOperation.DiscoveryEvidenceCreate, AccessOutcome.Allowed);
        }

        // PostgreSQL timestamps have microsecond precision; make first and replayed summaries identical.
        result = result with { CompletedAt = result.CompletedAt.AddTicks(-(result.CompletedAt.Ticks % 10)) };
        context.Set<DiscoveryRunRow>().Add(new DiscoveryRunRow
        {
            OwnerId = profile.Owner.Value,
            ProfileId = profile.Id.Value,
            SiteId = result.SiteId.Value,
            RequestId = result.RequestId,
            ProfileVersion = profile.Version,
            Status = result.Status,
            Failure = result.Failure,
            CompletedAt = result.CompletedAt,
            HighCount = result.HighCount,
            AmbiguousCount = result.AmbiguousCount,
        });
        foreach (var finding in findings)
        {
            context.Add(new DiscoveryRunObservationRow
            {
                OwnerId = profile.Owner.Value,
                ProfileId = profile.Id.Value,
                SiteId = result.SiteId.Value,
                RequestId = result.RequestId,
                ProfileVersion = profile.Version,
                ObservationId = finding.ObservationId
            });
        }
        await context.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return result;
    }

    private bool SameEvidence(ProfileMetadata profile, BrokerSiteId siteId, DiscoveryFinding finding,
        DiscoveryObservationRow existing)
    {
        byte[] expected = JsonSerializer.SerializeToUtf8Bytes(finding);
        try
        {
            byte[] actual = protector.UnprotectDiscovery(profile.Owner, profile.Id, siteId,
                finding.ObservationId, profile.Version, existing.ProtectedEvidence);
            try
            {
                return expected.AsSpan().SequenceEqual(actual);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(actual);
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(expected);
        }
    }
}
