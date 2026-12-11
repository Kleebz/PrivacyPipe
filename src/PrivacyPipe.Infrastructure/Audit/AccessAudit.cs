using PrivacyPipe.Domain.Profiles;
using PrivacyPipe.Infrastructure.Persistence;
using PrivacyPipe.Infrastructure.Retention;

namespace PrivacyPipe.Infrastructure.Audit;

internal enum AccessOperation
{
    ProfileCreate = 1,
    ProfileRead = 2,
    ProfileUpdate = 3,
    ProfileRevoke = 4,
    EvidenceCreate = 5,
    EvidenceRead = 6,
    DiscoveryEvidenceCreate = 7,
    ProfileExport = 8,
}

internal enum AccessOutcome
{
    Allowed = 1,
    Denied = 2,
    Failed = 3,
}

internal sealed class AccessAuditRow
{
    public Guid Id { get; init; }
    public Guid OperatorId { get; init; }
    public Guid ProfileId { get; init; }
    public Guid ObjectId { get; init; }
    public AccessOperation Operation { get; init; }
    public AccessOutcome Outcome { get; init; }
    public DateTimeOffset OccurredAt { get; init; }
}

internal static class AccessAudit
{
    internal static void Add(PrivacyPipeDbContext context, TimeProvider clock, OperatorId owner, ProfileId profileId,
        Guid objectId, AccessOperation operation, AccessOutcome outcome)
    {
        context.Set<AccessAuditRow>().Add(new AccessAuditRow
        {
            Id = Guid.NewGuid(),
            OperatorId = owner.Value,
            ProfileId = profileId.Value,
            ObjectId = objectId,
            Operation = operation,
            Outcome = outcome,
            OccurredAt = clock.GetUtcNow(),
        });
    }

    internal static async Task RecordAsync(PrivacyPipeDbContext context, TimeProvider clock, OperatorId owner,
        ProfileId profileId, Guid objectId, AccessOperation operation, AccessOutcome outcome, CancellationToken ct)
    {
        if (await DeletionMarkers.HasProfileAsync(context, owner.Value, profileId.Value, ct)) return;
        Add(context, clock, owner, profileId, objectId, operation, outcome);
        await context.SaveChangesAsync(ct);
    }
}
