using System.Net.Mail;
using System.Text;

namespace PrivacyPipe.Domain.Brokers;

public readonly record struct BrokerOrganizationId(string Value);
public readonly record struct BrokerSiteId(string Value);

public enum RegistrySourceKind
{
    PublicRegistry = 1,
    OfficialPublication = 2,
    FictionalFixture = 3,
}

public sealed record RegistryProvenance
{
    public RegistryProvenance(RegistrySourceKind kind, Uri source, DateTimeOffset reviewedAt)
    {
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentException("Invalid registry source kind.");
        }

        RegistryValidation.Https(source);
        if (kind == RegistrySourceKind.FictionalFixture && !source.IdnHost.EndsWith(".invalid", StringComparison.Ordinal))
        {
            throw new ArgumentException("Fictional sources must use a reserved invalid domain.");
        }

        Kind = kind;
        Source = source;
        ReviewedAt = reviewedAt.ToUniversalTime();
    }

    public RegistrySourceKind Kind { get; }
    public Uri Source { get; }
    public DateTimeOffset ReviewedAt { get; }
    public bool IsRelationshipEvidence => Kind is RegistrySourceKind.OfficialPublication or RegistrySourceKind.FictionalFixture;
}

public sealed record BrokerAlias
{
    public BrokerAlias(string name, RegistryProvenance evidence)
    {
        ArgumentNullException.ThrowIfNull(evidence);
        if (!evidence.IsRelationshipEvidence)
        {
            throw new ArgumentException("Alias ownership requires reviewed relationship evidence.");
        }

        Name = RegistryValidation.Text(name, 200);
        Evidence = evidence;
    }

    public string Name { get; }
    public RegistryProvenance Evidence { get; }
    public string Key => RegistryValidation.AliasKey(Name);
}

[Flags]
public enum BrokerCapability
{
    None = 0,
    ReadOnlyDiscovery = 1,
    RemovalRequest = 2,
    DirectInquiry = 4,
    VerifyRemoval = 8,
}

public enum BrokerChannelKind
{
    Unknown = 0,
    ReadOnlyDiscovery = 1,
    OptOutForm = 2,
    OptOutEmail = 3,
    PrivacyInquiry = 4,
}

public sealed record BrokerChannel
{
    public BrokerChannel(BrokerChannelKind kind, Uri? destination, bool enabled, RegistryProvenance? evidence)
    {
        if (!Enum.IsDefined(kind) || kind == BrokerChannelKind.Unknown && (enabled || destination is not null))
        {
            throw new ArgumentException("Unknown channels cannot be enabled or carry a destination.");
        }

        if (destination is not null)
        {
            if (kind == BrokerChannelKind.OptOutEmail)
            {
                if (!destination.IsAbsoluteUri || destination.Scheme != "mailto" ||
                    !MailAddress.TryCreate(destination.OriginalString[7..], out var address) ||
                    !string.Equals(address.Address, destination.OriginalString[7..], StringComparison.Ordinal) ||
                    destination.OriginalString.Contains('?') || destination.OriginalString.Contains('#'))
                {
                    throw new ArgumentException("Invalid official email channel.");
                }
            }
            else
            {
                RegistryValidation.Https(destination);
            }
        }

        if (enabled && (destination is null || evidence is null || !evidence.IsRelationshipEvidence))
        {
            throw new ArgumentException("Enabled channel requires a reviewed official destination.");
        }

        Kind = kind;
        Destination = destination;
        Enabled = enabled;
        Evidence = evidence;
    }

    public BrokerChannelKind Kind { get; }
    public Uri? Destination { get; }
    public bool Enabled { get; }
    public RegistryProvenance? Evidence { get; }
}

public sealed record BrokerPolicyMetadata
{
    public BrokerPolicyMetadata(Uri source, int minimumWaitDays, int maximumFollowUps, bool reviewed)
    {
        RegistryValidation.Https(source);
        if (minimumWaitDays is < 0 or > 365 || maximumFollowUps is < 0 or > 5)
        {
            throw new ArgumentException("Invalid broker policy metadata.");
        }

        Source = source;
        MinimumWaitDays = minimumWaitDays;
        MaximumFollowUps = maximumFollowUps;
        Reviewed = reviewed;
    }

    public Uri Source { get; }
    public int MinimumWaitDays { get; }
    public int MaximumFollowUps { get; }
    public bool Reviewed { get; }
}

public sealed record BrokerOrganization
{
    public BrokerOrganization(BrokerOrganizationId id, string name, RegistryProvenance provenance,
        IReadOnlyList<BrokerAlias>? aliases = null)
    {
        RegistryValidation.Slug(id.Value);
        ArgumentNullException.ThrowIfNull(provenance);
        Id = id;
        Name = RegistryValidation.Text(name, 200);
        Provenance = provenance;
        aliases ??= [];
        if (aliases.Count > 100 || aliases.Any(alias => alias is null) ||
            aliases.Select(alias => alias.Key).Distinct(StringComparer.Ordinal).Count() != aliases.Count)
        {
            throw new ArgumentException("Invalid or duplicate reviewed aliases.");
        }

        Aliases = Array.AsReadOnly(aliases.OrderBy(alias => alias.Key, StringComparer.Ordinal).ToArray());
    }

    public BrokerOrganizationId Id { get; }
    public string Name { get; }
    public RegistryProvenance Provenance { get; }
    public IReadOnlyList<BrokerAlias> Aliases { get; }
}

public sealed record BrokerSite
{
    public BrokerSite(BrokerSiteId id, BrokerOrganizationId organizationId, Uri homepage,
        RegistryProvenance relationshipEvidence, BrokerCapability capabilities, string adapterKey,
        string adapterVersion, BrokerPolicyMetadata policy, IReadOnlyList<BrokerChannel>? channels = null)
    {
        RegistryValidation.Slug(id.Value);
        RegistryValidation.Slug(organizationId.Value);
        RegistryValidation.Https(homepage);
        ArgumentNullException.ThrowIfNull(relationshipEvidence);
        ArgumentNullException.ThrowIfNull(policy);
        if (!relationshipEvidence.IsRelationshipEvidence)
        {
            throw new ArgumentException("Site ownership requires reviewed relationship evidence.");
        }

        if ((capabilities & ~(BrokerCapability.ReadOnlyDiscovery | BrokerCapability.RemovalRequest |
            BrokerCapability.DirectInquiry | BrokerCapability.VerifyRemoval)) != 0)
        {
            throw new ArgumentException("Invalid broker capability flags.");
        }

        RegistryValidation.Slug(adapterKey);
        if (!Version.TryParse(adapterVersion, out _))
        {
            throw new ArgumentException("Adapter version must be explicit and numeric.");
        }

        channels ??= [];
        if (channels.Count > 20 || channels.Any(channel => channel is null) ||
            channels.Select(channel => (channel.Kind, channel.Destination)).Distinct().Count() != channels.Count)
        {
            throw new ArgumentException("Invalid or duplicate channels.");
        }

        // A directory listing or a homepage is not an approved discovery or removal destination.
        foreach (BrokerChannel channel in channels.Where(channel => channel.Enabled))
        {
            BrokerCapability required = channel.Kind switch
            {
                BrokerChannelKind.ReadOnlyDiscovery => BrokerCapability.ReadOnlyDiscovery,
                BrokerChannelKind.OptOutForm => BrokerCapability.RemovalRequest,
                BrokerChannelKind.OptOutEmail => BrokerCapability.RemovalRequest,
                BrokerChannelKind.PrivacyInquiry => BrokerCapability.DirectInquiry,
                _ => BrokerCapability.None,
            };
            if (required == BrokerCapability.None || (capabilities & required) != required || !policy.Reviewed)
            {
                throw new ArgumentException("Enabled channel requires reviewed capability and policy.");
            }
        }

        if (relationshipEvidence.Kind == RegistrySourceKind.FictionalFixture &&
            (!homepage.IdnHost.EndsWith(".invalid", StringComparison.Ordinal) ||
                !policy.Source.IdnHost.EndsWith(".invalid", StringComparison.Ordinal) ||
                channels.Any(channel => channel.Destination is not null &&
                    (channel.Destination.Scheme == "mailto"
                        ? !channel.Destination.OriginalString.EndsWith(".invalid", StringComparison.Ordinal)
                        : !channel.Destination.IdnHost.EndsWith(".invalid", StringComparison.Ordinal)))))
        {
            throw new ArgumentException("Fictional sites and channels must use reserved invalid domains.");
        }

        Id = id;
        OrganizationId = organizationId;
        Homepage = homepage;
        RelationshipEvidence = relationshipEvidence;
        Capabilities = capabilities;
        AdapterKey = adapterKey;
        AdapterVersion = adapterVersion;
        Policy = policy;
        Channels = Array.AsReadOnly(channels.OrderBy(channel => channel.Kind)
            .ThenBy(channel => channel.Destination?.AbsoluteUri, StringComparer.Ordinal).ToArray());
    }

    public BrokerSiteId Id { get; }
    public BrokerOrganizationId OrganizationId { get; }
    public Uri Homepage { get; }
    public string Host => Homepage.IdnHost.ToLowerInvariant();
    public RegistryProvenance RelationshipEvidence { get; }
    public BrokerCapability Capabilities { get; }
    public string AdapterKey { get; }
    public string AdapterVersion { get; }
    public BrokerPolicyMetadata Policy { get; }
    public IReadOnlyList<BrokerChannel> Channels { get; }
}

public static class RegistryValidation
{
    public static void Slug(string? value)
    {
        if (string.IsNullOrEmpty(value) || value.Length > 64 || !char.IsAsciiLetterOrDigit(value[0]) ||
            !char.IsAsciiLetterOrDigit(value[^1]) ||
            value.Any(c => c is not (>= 'a' and <= 'z') and not (>= '0' and <= '9') and not '-'))
        {
            throw new ArgumentException("Invalid stable registry identifier.");
        }
    }

    internal static string Text(string? value, int max) =>
        string.IsNullOrWhiteSpace(value) || value.Length > max || value.Any(char.IsControl)
            ? throw new ArgumentException("Invalid registry text.")
            : value.Trim();

    public static string AliasKey(string name)
    {
        var value = Text(name, 200).Normalize(NormalizationForm.FormKC);
        var normalized = string.Join(' ', value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant();
        if (normalized.Length > 300)
        {
            throw new ArgumentException("Invalid registry alias key.");
        }

        return normalized;
    }

    internal static void Https(Uri? value)
    {
        if (value is null || !value.IsAbsoluteUri || value.Scheme != "https" || !value.IsDefaultPort ||
            value.HostNameType != UriHostNameType.Dns || string.IsNullOrEmpty(value.IdnHost) ||
            !string.IsNullOrEmpty(value.UserInfo) || !string.IsNullOrEmpty(value.Query) ||
            !string.IsNullOrEmpty(value.Fragment) || value.AbsoluteUri.Length > 2048)
        {
            throw new ArgumentException("Registry URLs must be absolute HTTPS locations without credentials or request data.");
        }
    }
}
