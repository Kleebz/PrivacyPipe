namespace PrivacyPipe.Domain.Discovery;

/// <summary>Transient identifying comparison data; never log or persist wholesale.</summary>
public sealed class ObservedIdentity
{
    public ObservedIdentity(string? name, string? email = null, string? phone = null, ObservedAddress? address = null)
    {
        Name = Field(name, 200);
        Email = Field(email, 254);
        Phone = Field(phone, 32);
        Address = address;
    }

    public string? Name { get; }
    public string? Email { get; }
    public string? Phone { get; }
    public ObservedAddress? Address { get; }

    internal static string? Field(string? value, int max)
    {
        if (value is null)
        {
            return null;
        }

        if (value.Length > max || value.Any(char.IsControl))
        {
            throw new ArgumentException("Invalid observed comparison field.");
        }

        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    public override string ToString() => "ObservedIdentity [redacted]";
}

public sealed class ObservedAddress
{
    public ObservedAddress(string? line1 = null, string? city = null, string? region = null,
        string? postalCode = null, string? countryCode = null)
    {
        Line1 = ObservedIdentity.Field(line1, 200);
        City = ObservedIdentity.Field(city, 120);
        Region = ObservedIdentity.Field(region, 120);
        PostalCode = ObservedIdentity.Field(postalCode, 32);
        CountryCode = ObservedIdentity.Field(countryCode, 2);
    }

    public string? Line1 { get; }
    public string? City { get; }
    public string? Region { get; }
    public string? PostalCode { get; }
    public string? CountryCode { get; }

    public override string ToString() => "ObservedAddress [redacted]";
}

public sealed class ObservedRecord
{
    public ObservedRecord(Guid id, ObservedIdentity identity, DateTimeOffset observedAt, DateTimeOffset? sourceAsOf)
    {
        if (id == Guid.Empty || sourceAsOf > observedAt || observedAt == default || sourceAsOf == default(DateTimeOffset))
        {
            throw new ArgumentException("Invalid observation identifier or timestamp.");
        }

        Id = id;
        Identity = identity ?? throw new ArgumentNullException(nameof(identity));
        ObservedAt = observedAt.ToUniversalTime();
        SourceAsOf = sourceAsOf?.ToUniversalTime();
    }

    public Guid Id { get; }
    public ObservedIdentity Identity { get; }
    public DateTimeOffset ObservedAt { get; }
    public DateTimeOffset? SourceAsOf { get; }

    public override string ToString() => "ObservedRecord [redacted]";
}
