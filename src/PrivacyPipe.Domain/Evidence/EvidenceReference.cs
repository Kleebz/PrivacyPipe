using PrivacyPipe.Domain.Profiles;

namespace PrivacyPipe.Domain.Evidence;

public readonly record struct EvidenceId(Guid Value)
{
    public bool IsEmpty => Value == Guid.Empty;
    public static EvidenceId New() => new(Guid.NewGuid());
}

public enum EvidenceCategory
{
    Discovery = 1,
    Correspondence = 2,
    Verification = 3,
}

/// <summary>
/// A protected reference only. No file retrieval, document upload, or outbound disclosure.
/// </summary>
public sealed class EvidenceReference
{
    public EvidenceReference(EvidenceId id, ProfileId profileId, EvidenceCategory category, string reference,
        DateTimeOffset createdAt)
    {
        if (id.IsEmpty || profileId.IsEmpty || !Enum.IsDefined(category))
        {
            throw new ArgumentException("Evidence identifiers or category are invalid.");
        }

        if (string.IsNullOrWhiteSpace(reference) || reference.Length > 2048 || reference.Any(char.IsControl))
        {
            throw new ArgumentException("Evidence reference is invalid.");
        }

        Id = id;
        ProfileId = profileId;
        Category = category;
        Reference = reference.Trim();
        CreatedAt = createdAt.ToUniversalTime();
    }

    public EvidenceId Id { get; }
    public ProfileId ProfileId { get; }
    public EvidenceCategory Category { get; }
    public string Reference { get; }
    public DateTimeOffset CreatedAt { get; }

    public override string ToString() => "EvidenceReference [redacted]";
}
