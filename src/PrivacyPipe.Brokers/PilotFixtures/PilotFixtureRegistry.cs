using PrivacyPipe.Application.Brokers;
using PrivacyPipe.Domain.Brokers;

namespace PrivacyPipe.Brokers.PilotFixtures;

/// <summary>Three reviewed-in-repository fictional procedures, never real-world registry entries.</summary>
public sealed class PilotFixtureRegistry
{
    public PilotFixtureRegistry(DateTimeOffset reviewedAt)
    {
        if (reviewedAt == default) throw new ArgumentException("Explicit fixture review date required.");
        DirectoryEmail = Create("pilot-fixture-directory-email", "directory-email.fixture.invalid", "pilot-directory-email",
            BrokerCapability.ReadOnlyDiscovery | BrokerCapability.RemovalRequest, reviewedAt,
            (BrokerChannelKind.ReadOnlyDiscovery, "https://directory-email.fixture.invalid/listing"),
            (BrokerChannelKind.OptOutEmail, "mailto:fixtures@directory-email.fixture.invalid"));
        ManualForm = Create("pilot-fixture-manual-form", "manual-form.fixture.invalid", "pilot-manual-form",
            BrokerCapability.ReadOnlyDiscovery | BrokerCapability.RemovalRequest, reviewedAt,
            (BrokerChannelKind.ReadOnlyDiscovery, "https://manual-form.fixture.invalid/listing"),
            (BrokerChannelKind.OptOutForm, "https://manual-form.fixture.invalid/review-form"));
        DirectInquiry = Create("pilot-fixture-direct-inquiry", "direct-inquiry.fixture.invalid", "pilot-direct-inquiry",
            BrokerCapability.DirectInquiry, reviewedAt,
            (BrokerChannelKind.PrivacyInquiry, "https://direct-inquiry.fixture.invalid/inquiry"));
    }

    public BrokerSite DirectoryEmail { get; }
    public BrokerSite ManualForm { get; }
    public BrokerSite DirectInquiry { get; }

    public RegistryImport Import() => new(
        [Organization(DirectoryEmail, "Synthetic Directory Email"), Organization(ManualForm, "Synthetic Manual Form"),
         Organization(DirectInquiry, "Synthetic Inquiry Only")],
        [DirectoryEmail, ManualForm, DirectInquiry]);

    private static BrokerOrganization Organization(BrokerSite site, string name) =>
        new(site.OrganizationId, name, site.RelationshipEvidence);

    private static BrokerSite Create(string id, string host, string adapter, BrokerCapability capabilities,
        DateTimeOffset reviewedAt, params (BrokerChannelKind Kind, string Destination)[] channels)
    {
        var provenance = new RegistryProvenance(RegistrySourceKind.FictionalFixture,
            new Uri($"https://{host}/fictional-procedure-v1"), reviewedAt);
        return new(new(id), new(id + "-org"), new Uri($"https://{host}"), provenance,
            capabilities, adapter, "1.0", new BrokerPolicyMetadata(provenance.Source, 14, 2, true),
            channels.Select(channel => new BrokerChannel(channel.Kind, new Uri(channel.Destination), true, provenance)).ToArray());
    }
}
