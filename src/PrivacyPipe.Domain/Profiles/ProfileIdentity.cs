namespace PrivacyPipe.Domain.Profiles;

public readonly record struct ProfileId(Guid Value)
{
    public bool IsEmpty => Value == Guid.Empty;
    public static ProfileId New() => new(Guid.NewGuid());
}

public readonly record struct OperatorId(Guid Value)
{
    public bool IsEmpty => Value == Guid.Empty;
}

[Flags]
public enum ProfileScope
{
    None = 0,
    Discovery = 1,
    Removal = 2,
    Monitoring = 4,
}

public enum AuthorizationKind
{
    Self = 1,
    AuthorizedPerson = 2,
}

public enum AuthorizationStatus
{
    Active = 1,
    Revoked = 2,
}
