using Microsoft.VisualStudio.TestTools.UnitTesting;
using PrivacyPipe.Domain.Brokers;

namespace PrivacyPipe.Domain.Tests;

[TestClass]
public sealed class BrokerRegistryTests
{
    private static readonly DateTimeOffset ReviewedAt = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static RegistryProvenance Fictional => new(RegistrySourceKind.FictionalFixture,
        new Uri("https://registry.fixture.invalid/review"), ReviewedAt);

    [TestMethod]
    public void AliasesRequireRelationshipEvidenceAndNormalizeExactly()
    {
        var directory = new RegistryProvenance(RegistrySourceKind.PublicRegistry,
            new Uri("https://registry.fixture.invalid/list"), ReviewedAt);
        Assert.ThrowsExactly<ArgumentException>(() => new BrokerAlias("Fixture Alias", directory));
        var alias = new BrokerAlias(" Fixture  Alias ", Fictional);
        Assert.AreEqual("FIXTURE ALIAS", alias.Key);
        Assert.ThrowsExactly<ArgumentException>(() => new BrokerOrganization(new("alpha"), "Fixture Org", Fictional,
            [alias, new BrokerAlias("fixture alias", Fictional)]));
    }

    [TestMethod]
    public void UnknownAndUnreviewedChannelsCannotBeEnabled()
    {
        var unknown = new BrokerChannel(BrokerChannelKind.Unknown, null, false, null);
        Assert.IsFalse(unknown.Enabled);
        Assert.ThrowsExactly<ArgumentException>(() => new BrokerChannel(BrokerChannelKind.Unknown, null, true, Fictional));
        Assert.ThrowsExactly<ArgumentException>(() => new BrokerChannel(BrokerChannelKind.ReadOnlyDiscovery,
            new Uri("https://alpha.fixture.invalid/records"), true, null));
        Assert.ThrowsExactly<ArgumentException>(() => new BrokerChannel(BrokerChannelKind.OptOutForm,
            new Uri("https://alpha.fixture.invalid/form?secret=fixture"), true, Fictional));
    }

    [TestMethod]
    public void SiteRequiresReviewedLinkAndMatchingCapabilityAndPolicy()
    {
        var directory = new RegistryProvenance(RegistrySourceKind.PublicRegistry,
            new Uri("https://registry.fixture.invalid/list"), ReviewedAt);
        var policy = new BrokerPolicyMetadata(new Uri("https://alpha.fixture.invalid/policy"), 14, 2, true);
        var channel = new BrokerChannel(BrokerChannelKind.ReadOnlyDiscovery,
            new Uri("https://alpha.fixture.invalid/records"), true, Fictional);
        Assert.ThrowsExactly<ArgumentException>(() => new BrokerSite(new("alpha"), new("org"), new Uri("https://alpha.fixture.invalid"),
            directory, BrokerCapability.ReadOnlyDiscovery, "fixture", "1.0", policy, [channel]));
        Assert.ThrowsExactly<ArgumentException>(() => new BrokerSite(new("alpha"), new("org"), new Uri("https://alpha.fixture.invalid"),
            Fictional, BrokerCapability.None, "fixture", "1.0", policy, [channel]));
        var site = new BrokerSite(new("alpha"), new("org"), new Uri("https://alpha.fixture.invalid"),
            Fictional, BrokerCapability.ReadOnlyDiscovery, "fixture", "1.0", policy, [channel]);
        Assert.AreEqual("alpha.fixture.invalid", site.Host);
        Assert.IsTrue(site.Channels[0].Enabled);
    }
}
