using Microsoft.EntityFrameworkCore;
using PrivacyPipe.Infrastructure.Persistence;
using PrivacyPipe.Infrastructure.Policy;

namespace PrivacyPipe.Infrastructure.Recovery;

public enum WorkerObservation { NotObserved = 1, Disabled }
public sealed record WorkerCapability(string Role, string Capability, WorkerObservation Observation);
public sealed record LocalOpsStatus(bool DatabaseReachable, bool GloballyPaused, bool DryRun, bool OutboundEnabled,
    IReadOnlyList<WorkerCapability> Workers);

public sealed class LocalOpsStatusService(PrivacyPipeDbContext db)
{
    public async Task<LocalOpsStatus> ReadAsync(CancellationToken ct)
    {
        bool paused = await db.Set<PolicyPauseRow>().AsNoTracking().Where(row => row.Target == "").Select(row => row.Paused).SingleAsync(ct);
        // Successful DB read proves current reachability; API deliberately does not connect to Temporal/providers.
        return new(true, paused, true, false,
        [
            new("Standard", "Local fixture workflows", WorkerObservation.NotObserved),
            new("Browser", "Offline fictional preview", WorkerObservation.NotObserved),
            new("Agent", "Mock-only advisory", WorkerObservation.Disabled)
        ]);
    }
}
