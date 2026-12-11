using System.Net.Mail;
using System.Text;
using PrivacyPipe.Domain.Profiles;

namespace PrivacyPipe.Domain.Discovery;

public enum MatchOutcome
{
    High = 1,
    Ambiguous = 2,
    NoMatch = 3,
}

public enum MatchReason
{
    NameMatch = 1,
    AliasMatch = 2,
    NameConflict = 3,
    NameUnavailable = 4,
    EmailMatch = 5,
    EmailConflict = 6,
    EmailUnavailable = 7,
    PhoneMatch = 8,
    PhoneConflict = 9,
    PhoneUnavailable = 10,
    AddressMatch = 11,
    HistoricalAddressMatch = 12,
    AddressOutsideValidity = 13,
    AddressConflict = 14,
    AddressUnavailable = 15,
    FreshEvidence = 16,
    StaleEvidence = 17,
    UnknownFreshness = 18,
    FutureObservation = 19,
    InsufficientCorroboration = 20,
}

public sealed class MatchDecision
{
    internal MatchDecision(MatchOutcome outcome, IReadOnlyList<MatchReason> reasons)
    {
        Outcome = outcome;
        Reasons = Array.AsReadOnly(reasons.ToArray());
    }

    public MatchOutcome Outcome { get; }
    public IReadOnlyList<MatchReason> Reasons { get; }

    public override string ToString() => $"{Outcome}: {string.Join(", ", Reasons)}";
}

/// <summary>
/// Pure comparison of an explicitly authorized profile with a single supplied synthetic observation.
/// No lookup, enrichment, global index, probability, or external side effect.
/// </summary>
public static class IdentityMatcher
{
    // Conservative initial policy, validated against labeled synthetic cases only.
    public static readonly TimeSpan MaximumEvidenceAge = TimeSpan.FromDays(30);

    public static MatchDecision Evaluate(Profile profile, ObservedRecord observation, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(profile);
        ArgumentNullException.ThrowIfNull(observation);
        if (!profile.Metadata.Allows(ProfileScope.Discovery))
        {
            throw new InvalidOperationException("Profile is not authorized for discovery.");
        }

        List<MatchReason> reasons = [];
        var details = profile.Details;
        var identity = observation.Identity;
        var name = NormalizeText(identity.Name);
        var primary = NormalizeText(details.FullName);
        bool nameMatch = name is not null && name == primary;
        bool aliasMatch = name is not null && !nameMatch && details.Aliases.Any(alias => NormalizeText(alias) == name);
        reasons.Add(nameMatch ? MatchReason.NameMatch : aliasMatch ? MatchReason.AliasMatch :
            name is null || primary is null ? MatchReason.NameUnavailable : MatchReason.NameConflict);

        var email = Compare(NormalizeEmail(details.Email), NormalizeEmail(identity.Email));
        reasons.Add(email switch
        {
            Comparison.Match => MatchReason.EmailMatch,
            Comparison.Conflict => MatchReason.EmailConflict,
            _ => MatchReason.EmailUnavailable,
        });

        var phone = Compare(NormalizePhone(details.Phone), NormalizePhone(identity.Phone));
        reasons.Add(phone switch
        {
            Comparison.Match => MatchReason.PhoneMatch,
            Comparison.Conflict => MatchReason.PhoneConflict,
            _ => MatchReason.PhoneUnavailable,
        });

        MatchReason address = CompareAddress(details.Addresses, identity.Address, observation.SourceAsOf);
        reasons.Add(address);

        MatchReason freshness = Freshness(observation, now);
        reasons.Add(freshness);

        int corroborators = (email == Comparison.Match ? 1 : 0) + (phone == Comparison.Match ? 1 : 0) +
            (address is MatchReason.AddressMatch or MatchReason.HistoricalAddressMatch ? 1 : 0);
        bool contradiction = reasons.Any(reason => reason is MatchReason.NameConflict or MatchReason.EmailConflict or
            MatchReason.PhoneConflict or MatchReason.AddressConflict or MatchReason.AddressOutsideValidity);
        bool knownName = nameMatch || aliasMatch;
        if (knownName && corroborators >= 2 && !contradiction && freshness == MatchReason.FreshEvidence)
        {
            return new(MatchOutcome.High, reasons);
        }

        reasons.Add(MatchReason.InsufficientCorroboration);
        // NoMatch means no positive comparison in this observation, not proof the person is absent.
        return new(knownName || corroborators > 0 || address == MatchReason.AddressOutsideValidity
            ? MatchOutcome.Ambiguous : MatchOutcome.NoMatch, reasons);
    }

    private static MatchReason Freshness(ObservedRecord observation, DateTimeOffset now)
    {
        if (observation.ObservedAt > now || observation.SourceAsOf > now)
        {
            return MatchReason.FutureObservation;
        }

        if (now - observation.ObservedAt > MaximumEvidenceAge)
        {
            return MatchReason.StaleEvidence;
        }

        if (observation.SourceAsOf is null)
        {
            return MatchReason.UnknownFreshness;
        }

        return now - observation.SourceAsOf.Value > MaximumEvidenceAge ? MatchReason.StaleEvidence : MatchReason.FreshEvidence;
    }

    private static MatchReason CompareAddress(IReadOnlyList<ProfileAddress> addresses, ObservedAddress? observed,
        DateTimeOffset? sourceAsOf)
    {
        var candidate = observed is null ? null : CompleteAddress(observed.Line1, observed.City, observed.Region,
            observed.PostalCode, observed.CountryCode);
        if (candidate is null)
        {
            return MatchReason.AddressUnavailable;
        }

        var complete = addresses.Select(address => (Address: address,
            Value: CompleteAddress(address.Line1, address.City, address.Region, address.PostalCode, address.CountryCode)))
            .Where(item => item.Value is not null).ToArray();
        if (complete.Length == 0)
        {
            return MatchReason.AddressUnavailable;
        }

        var matching = complete.Where(item => item.Value!.Matches(candidate)).ToArray();
        if (matching.Length == 0)
        {
            return MatchReason.AddressConflict;
        }

        // Date validity is evaluated against the source date, never the retrieval date.
        if (sourceAsOf is null)
        {
            return MatchReason.AddressUnavailable;
        }

        DateOnly day = DateOnly.FromDateTime(sourceAsOf.Value.UtcDateTime);
        var valid = matching.Where(item => (item.Address.ValidFrom is null || item.Address.ValidFrom <= day) &&
            (item.Address.ValidTo is null || item.Address.ValidTo >= day)).ToArray();
        if (valid.Any(item => item.Address.ValidTo is null))
        {
            return MatchReason.AddressMatch;
        }

        return valid.Length > 0 ? MatchReason.HistoricalAddressMatch : MatchReason.AddressOutsideValidity;
    }

    private static ComparableAddress? CompleteAddress(string? line, string? city, string? region, string? postal,
        string? country)
    {
        var street = NormalizeText(line);
        var locality = NormalizeText(city);
        var postcode = NormalizeText(postal);
        var code = NormalizeText(country);
        if (street is null || locality is null || postcode is null || code is not { Length: 2 } ||
            code.Any(c => !char.IsAsciiLetter(c)))
        {
            return null;
        }

        // A supplied but masked region cannot be quietly treated as exact.
        var area = NormalizeText(region);
        if (!string.IsNullOrWhiteSpace(region) && area is null)
        {
            return null;
        }

        return new(street, locality, area, postcode, code);
    }

    private sealed record ComparableAddress(string Line, string City, string? Region, string Postal, string Country)
    {
        public bool Matches(ComparableAddress other) =>
            Line == other.Line && City == other.City && Postal == other.Postal && Country == other.Country &&
            (Region is null || other.Region is null || Region == other.Region);
    }

    private static Comparison Compare(string? first, string? second) =>
        first is null || second is null ? Comparison.Unavailable :
        first == second ? Comparison.Match : Comparison.Conflict;

    private enum Comparison { Unavailable, Match, Conflict }

    private static bool IsMasked(string value) => value.Any(c => c is '*' or '?' or '•' or '…' or '＊' or '？');

    private static string? NormalizeText(string? input)
    {
        if (string.IsNullOrWhiteSpace(input) || IsMasked(input))
        {
            return null;
        }

        try
        {
            return string.Join(' ', input.Normalize(NormalizationForm.FormKC)
                .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant();
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private static string? NormalizeEmail(string? input)
    {
        if (string.IsNullOrWhiteSpace(input) || IsMasked(input) ||
            !MailAddress.TryCreate(input, out var address) || address.Address != input)
        {
            return null;
        }

        // Preserve local-part spelling; only the domain is case-insensitive.
        return $"{address.User}@{address.Host.ToLowerInvariant()}";
    }

    private static string? NormalizePhone(string? input)
    {
        if (string.IsNullOrWhiteSpace(input) || IsMasked(input) || input[0] != '+')
        {
            return null;
        }

        string digits = new(input[1..].Where(c => c is not (' ' or '-' or '(' or ')' or '.')).ToArray());
        if (digits.Length is < 7 or > 15 || digits[0] == '0' || digits.Any(c => !char.IsAsciiDigit(c)))
        {
            return null;
        }

        return "+" + digits;
    }
}
