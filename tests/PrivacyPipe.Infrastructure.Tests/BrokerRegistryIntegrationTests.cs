using Microsoft.VisualStudio.TestTools.UnitTesting;
using PrivacyPipe.Application.Brokers;
using PrivacyPipe.Domain.Brokers;
using PrivacyPipe.Infrastructure.Brokers;

namespace PrivacyPipe.Infrastructure.Tests;

[TestClass]
[TestCategory("Integration")]
public sealed class BrokerRegistryIntegrationTests
{
    private static readonly DateTimeOffset ReviewedAt = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static RegistryProvenance Evidence => new(RegistrySourceKind.FictionalFixture,
        new Uri("https://registry.fixture.invalid/review"), ReviewedAt);

    [TestMethod]
    public async Task ReviewedImportIsIdempotentAndAliasResolutionIsEvidenceBased()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var ct = timeout.Token;
        await using var context = await TestDatabase.OpenVerifiedAsync(ct);
        var service = new BrokerRegistryService(new BrokerRegistryRepository(context), TimeProvider.System);
        string suffix = Guid.NewGuid().ToString("N")[..8];
        var org = new BrokerOrganization(new("org-" + suffix), "Fixture Organization", Evidence,
            [new BrokerAlias("Fixture Alias " + suffix, Evidence)]);
        var site = Site("site-" + suffix, org.Id, suffix);
        var anotherSite = Site("site-two-" + suffix, org.Id, "two-" + suffix);
        var batch = new RegistryImport([org], [site, anotherSite]);

        var first = await service.ImportReviewedAsync(batch, ct);
        Assert.AreEqual(new RegistryImportResult(1, 2, 0), first);
        Assert.AreEqual(new RegistryImportResult(0, 0, 3), await service.ImportReviewedAsync(batch, ct));
        Assert.AreEqual(org.Id, await service.ResolveVerifiedAliasAsync(" fixture  alias " + suffix, ct));
        Assert.IsNull(await service.ResolveVerifiedAliasAsync("Fixture Organization", ct)); // names aren't inferred aliases
        var loaded = await service.GetSiteAsync(site.Id, ct);
        Assert.IsNotNull(loaded);
        Assert.AreEqual(org.Id, loaded.OrganizationId);
        Assert.AreEqual("fixture", loaded.AdapterKey);
        Assert.IsFalse(loaded.Channels.Single(c => c.Kind == BrokerChannelKind.Unknown).Enabled);
    }

    [TestMethod]
    public async Task DuplicateAndConflictingImportsAreRejectedAtomically()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var ct = timeout.Token;
        await using var context = await TestDatabase.OpenVerifiedAsync(ct);
        var service = new BrokerRegistryService(new BrokerRegistryRepository(context), TimeProvider.System);
        string suffix = Guid.NewGuid().ToString("N")[..8];
        var org = new BrokerOrganization(new("org-" + suffix), "Fixture Org", Evidence,
            [new BrokerAlias("Verified " + suffix, Evidence)]);
        var site = Site("site-" + suffix, org.Id, suffix);
        await Assert.ThrowsExactlyAsync<ArgumentException>(async () =>
            await service.ImportReviewedAsync(new RegistryImport([org, org], [site]), ct));
        await service.ImportReviewedAsync(new RegistryImport([org], [site]), ct);
        var conflicting = new BrokerOrganization(new("other-" + suffix), "Different Fixture", Evidence,
            [new BrokerAlias("Verified " + suffix, Evidence)]);
        await Assert.ThrowsExactlyAsync<RegistryConflictException>(() =>
            service.ImportReviewedAsync(new RegistryImport([conflicting], []), ct));
        var unknown = Site("unknown-" + suffix, new("absent-" + suffix), "unknown-" + suffix);
        var valid = Site("valid-" + suffix, org.Id, "valid-" + suffix);
        await Assert.ThrowsExactlyAsync<RegistryConflictException>(() =>
            service.ImportReviewedAsync(new RegistryImport([], [valid, unknown]), ct));
        Assert.IsNull(await service.GetSiteAsync(valid.Id, ct));
        Assert.AreEqual(org.Id, await service.ResolveVerifiedAliasAsync("Verified " + suffix, ct));
    }

    private static BrokerSite Site(string id, BrokerOrganizationId org, string host) => new(new(id), org,
        new Uri($"https://{host}.fixture.invalid"), Evidence, BrokerCapability.ReadOnlyDiscovery, "fixture", "1.0",
        new BrokerPolicyMetadata(new Uri($"https://{host}.fixture.invalid/policy"), 14, 2, true),
        [new BrokerChannel(BrokerChannelKind.ReadOnlyDiscovery, new Uri($"https://{host}.fixture.invalid/discovery"), true, Evidence),
            new BrokerChannel(BrokerChannelKind.Unknown, null, false, null)]);
}
