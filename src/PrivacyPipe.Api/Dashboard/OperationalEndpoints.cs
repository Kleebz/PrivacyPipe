using System.Security.Claims;
using PrivacyPipe.Application.Notifications;
using PrivacyPipe.Application.Retention;
using PrivacyPipe.Domain.Brokers;
using PrivacyPipe.Domain.Profiles;
using PrivacyPipe.Infrastructure.Brokers;
using PrivacyPipe.Infrastructure.Dashboard;
using PrivacyPipe.Infrastructure.Monitoring;
using PrivacyPipe.Infrastructure.Notifications;
using PrivacyPipe.Infrastructure.Policy;
using PrivacyPipe.Infrastructure.Retention;

namespace PrivacyPipe.Api.Dashboard;

public sealed record PauseRequest(bool Paused);
public sealed record ScheduleRequest(Guid ProfileId, string Site, int MinimumDays);
public sealed record NotificationPreference(bool Enabled, string? FixtureRecipient, string TimeZoneId, TimeOnly DailyAt, DayOfWeek WeeklyDay);
public sealed record ExportRequest(bool Confirmed);
public sealed record PurgeRequest(Guid Version, string Confirmation);
public sealed record FixtureSiteOption(string Site, string Organization);

internal static class OperationalEndpoints
{
    internal static void MapOperationalEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api").RequireAuthorization("OperatorOnly");
        group.MapPost("/ops/pause", async (PauseRequest request, LocalPolicyJournal policy, CancellationToken ct) =>
        {
            await policy.SetPauseAsync(null, request.Paused, ct);
            return Results.NoContent();
        });
        group.MapGet("/audit", async (ClaimsPrincipal user, DashboardAuditService audit, CancellationToken ct) =>
            await audit.ListAsync(Owner(user), ct));
        group.MapGet("/schedules", async (ClaimsPrincipal user, FixtureScanStore store, CancellationToken ct) =>
            await store.ListAsync(Owner(user), ct));
        group.MapGet("/schedules/sites", async (BrokerRegistryRepository registry, CancellationToken ct) =>
            (await registry.ListSitesAsync(0, 100, ct)).Where(site => site.RelationshipEvidence.Kind == RegistrySourceKind.FictionalFixture &&
                site.Policy.Reviewed && site.Channels.Any(c => c.Enabled && c.Kind == BrokerChannelKind.ReadOnlyDiscovery))
            .Select(site => new FixtureSiteOption(site.Id.Value, site.OrganizationId.Value)).ToArray());
        group.MapPost("/schedules", async (ScheduleRequest request, ClaimsPrincipal user, FixtureScanStore store, CancellationToken ct) =>
        {
            RegistryValidation.Slug(request.Site);
            try
            {
                return await store.RegisterAsync(Owner(user), new(request.ProfileId), new(request.Site), request.MinimumDays, ct) is { } schedule
                    ? Results.Ok(schedule) : Results.NotFound();
            }
            catch (InvalidOperationException) { return Results.Conflict(); }
        });
        group.MapPost("/schedules/{profile:guid}/{site}/pause", async (Guid profile, string site, PauseRequest request,
            ClaimsPrincipal user, FixtureScanStore store, CancellationToken ct) =>
        {
            RegistryValidation.Slug(site);
            return await store.SetPausedAsync(Owner(user), new(profile), new(site), request.Paused, ct)
                ? Results.NoContent() : Results.NotFound();
        });
        group.MapGet("/notifications/settings", async (ClaimsPrincipal user, FixtureNotificationJournal journal, CancellationToken ct) =>
        {
            var settings = await journal.FindSettingsAsync(Owner(user), ct) ?? new NotificationSettings(false, null, "UTC", new(9, 0), DayOfWeek.Monday);
            return new NotificationPreference(settings.Enabled, settings.FixtureRecipient, settings.TimeZoneId, settings.DailyAt, settings.WeeklyDay);
        });
        group.MapPost("/notifications/settings", async (NotificationPreference request, ClaimsPrincipal user, FixtureNotificationJournal journal, CancellationToken ct) =>
        {
            await journal.ConfigureAsync(Owner(user), new(request.Enabled, request.FixtureRecipient, request.TimeZoneId,
                request.DailyAt, request.WeeklyDay), ct);
            return Results.NoContent();
        });
        group.MapGet("/profiles/purge-capability", (ProfilePurgeService purge) => new { Available = purge.HasIndependentManifest });
        group.MapPost("/profiles/{id:guid}/export", async (Guid id, ExportRequest request, ClaimsPrincipal user, ProfileExportService export, CancellationToken ct) =>
        {
            if (!request.Confirmed) return Results.BadRequest();
            var result = await export.ExportAsync(Owner(user), new(id), ct);
            return result.Status switch
            {
                ExportStatus.Exported => Results.File(result.Encrypted!, "application/octet-stream", $"privacypipe-export-{result.ExportId:N}.ppx"),
                ExportStatus.TooLarge => Results.Conflict(),
                _ => Results.NotFound(),
            };
        });
        group.MapPost("/profiles/{id:guid}/purge", async (Guid id, PurgeRequest request, ClaimsPrincipal user, ProfilePurgeService purge, CancellationToken ct) =>
        {
            if (request.Confirmation != "PURGE" || request.Version == Guid.Empty) return Results.BadRequest();
            if (!purge.HasIndependentManifest) return Results.Conflict();
            var result = await purge.PurgeAsync(Owner(user), new(id), request.Version, true, ct);
            return result.Status switch
            {
                PurgeStatus.Purged or PurgeStatus.AlreadyPurged => Results.Ok(result),
                PurgeStatus.VersionConflict => Results.Conflict(),
                _ => Results.NotFound()
            };
        });
    }

    private static OperatorId Owner(ClaimsPrincipal user) => new(Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!));
}
