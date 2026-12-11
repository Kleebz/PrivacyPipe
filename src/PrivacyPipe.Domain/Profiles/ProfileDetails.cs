using System.Net.Mail;

namespace PrivacyPipe.Domain.Profiles;

/// <summary>
/// Minimal identifying information. Do not log or put this in workflow histories.
/// </summary>
public sealed class ProfileDetails
{
    public ProfileDetails(string fullName, IReadOnlyList<string>? aliases = null,
        IReadOnlyList<ProfileAddress>? addresses = null, string? email = null, string? phone = null)
    {
        FullName = ProfileValidation.RequiredText(fullName, 200, nameof(fullName));
        aliases ??= [];
        addresses ??= [];
        if (aliases.Count > 20 || addresses.Count > 20)
        {
            throw new ArgumentException("At most 20 aliases and 20 addresses are allowed.");
        }

        var normalized = aliases.Select(alias => ProfileValidation.RequiredText(alias, 200, nameof(aliases))).ToArray();
        if (normalized.Distinct(StringComparer.OrdinalIgnoreCase).Count() != normalized.Length ||
            normalized.Contains(FullName, StringComparer.OrdinalIgnoreCase))
        {
            throw new ArgumentException("Aliases must be distinct from each other and the primary name.");
        }

        if (addresses.Any(address => address is null))
        {
            throw new ArgumentException("Addresses must not contain null entries.");
        }

        Aliases = Array.AsReadOnly(normalized);
        Addresses = Array.AsReadOnly(addresses.ToArray());
        Email = ValidateEmail(email);
        Phone = ValidatePhone(phone);
    }

    public string FullName { get; }
    public IReadOnlyList<string> Aliases { get; }
    public IReadOnlyList<ProfileAddress> Addresses { get; }
    public string? Email { get; }
    public string? Phone { get; }

    public override string ToString() => "ProfileDetails [redacted]";

    private static string? ValidateEmail(string? email)
    {
        if (email is null)
        {
            return null;
        }

        string value = ProfileValidation.RequiredText(email, 254, nameof(email));
        if (!MailAddress.TryCreate(value, out var address) ||
            !string.Equals(address.Address, value, StringComparison.Ordinal))
        {
            throw new ArgumentException("Email must be a single email address.");
        }

        return value;
    }

    private static string? ValidatePhone(string? phone)
    {
        if (phone is null)
        {
            return null;
        }

        string value = ProfileValidation.RequiredText(phone, 16, nameof(phone));
        if (value.Length is < 8 or > 16 || value[0] != '+' || value[1] == '0' ||
            !value.AsSpan(1).ContainsOnlyAsciiDigits())
        {
            throw new ArgumentException("Phone must have an international calling code and 7–15 digits.");
        }

        return value;
    }
}

public sealed class ProfileAddress
{
    public ProfileAddress(string city, string countryCode, string? line1 = null,
        string? region = null, string? postalCode = null, DateOnly? validFrom = null, DateOnly? validTo = null)
    {
        City = ProfileValidation.RequiredText(city, 120, nameof(city));
        CountryCode = ProfileValidation.RequiredText(countryCode, 2, nameof(countryCode)).ToUpperInvariant();
        if (CountryCode.Length != 2 || CountryCode.Any(c => !char.IsAsciiLetter(c)))
        {
            throw new ArgumentException("Country code must be two ASCII letters.");
        }

        Line1 = ProfileValidation.OptionalText(line1, 200, nameof(line1));
        Region = ProfileValidation.OptionalText(region, 120, nameof(region));
        PostalCode = ProfileValidation.OptionalText(postalCode, 32, nameof(postalCode));
        if (validFrom.HasValue && validTo.HasValue && validFrom > validTo)
        {
            throw new ArgumentException("Address validity dates are out of order.");
        }

        ValidFrom = validFrom;
        ValidTo = validTo;
    }

    public string City { get; }
    public string CountryCode { get; }
    public string? Line1 { get; }
    public string? Region { get; }
    public string? PostalCode { get; }
    public DateOnly? ValidFrom { get; }
    public DateOnly? ValidTo { get; }

    public override string ToString() => "ProfileAddress [redacted]";
}

internal static class ProfileValidation
{
    public static string RequiredText(string? value, int maximumLength, string field)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > maximumLength || value.Any(char.IsControl))
        {
            throw new ArgumentException($"Invalid {field}.");
        }

        return value.Trim();
    }

    public static string? OptionalText(string? value, int maximumLength, string field) =>
        value is null ? null : RequiredText(value, maximumLength, field);

    public static bool ContainsOnlyAsciiDigits(this ReadOnlySpan<char> text)
    {
        foreach (char value in text)
        {
            if (!char.IsAsciiDigit(value))
            {
                return false;
            }
        }

        return true;
    }
}
