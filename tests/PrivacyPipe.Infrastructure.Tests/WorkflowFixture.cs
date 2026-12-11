using Microsoft.VisualStudio.TestTools.UnitTesting;
using PrivacyPipe.Application.Brokers;
using PrivacyPipe.Application.Discovery;
using PrivacyPipe.Application.Policy;
using PrivacyPipe.Application.Profiles;
using PrivacyPipe.Brokers.Fixtures;
using PrivacyPipe.Domain.Brokers;
using PrivacyPipe.Domain.Discovery;
using PrivacyPipe.Domain.Profiles;
using PrivacyPipe.Infrastructure.Brokers;
using PrivacyPipe.Infrastructure.Cases;
using PrivacyPipe.Infrastructure.Discovery;
using PrivacyPipe.Infrastructure.Persistence;
using PrivacyPipe.Infrastructure.Profiles;
using PrivacyPipe.Infrastructure.Protection;

namespace PrivacyPipe.Infrastructure.Tests;

internal static class WorkflowFixture
{
    internal static async Task<PolicyRequest> CreateAsync(PrivacyPipeDbContext context, TimeProvider clock, string suffix,
        CancellationToken ct, BrokerOrganizationId? existingOrg = null, bool emailChannel = false, OperatorId? assignedOwner = null, bool formEmailAlternative = false, AuthenticatedPayloadProtector? fixtureProtector = null, ProfileScope scope = ProfileScope.Discovery | ProfileScope.Removal)
    {
        using var keys = fixtureProtector is null ? TestProtectionKeys.Create() : null;
        var protector = fixtureProtector ?? new AuthenticatedPayloadProtector(keys!);
        var profiles = new ProfileService(new ProfileRepository(context, protector, clock), clock);
        var owner = assignedOwner ?? new OperatorId(Guid.NewGuid());
        var profile = await profiles.CreateAsync(owner, AuthorizationKind.Self, scope, true,
            new ProfileDetails("Synthetic Workflow", email: "fixture@example.invalid", phone: "+12025550100"), ct);
        var registry = new BrokerRegistryService(new BrokerRegistryRepository(context), clock);
        var provenance = new RegistryProvenance(RegistrySourceKind.FictionalFixture, new Uri("https://registry.fixture.invalid/workflow"), clock.GetUtcNow().AddDays(-1));
        var org = existingOrg ?? new BrokerOrganizationId("workflow-" + suffix);
        string host = $"https://workflow-{suffix}.fixture.invalid";
        List<BrokerChannel> channels =
            [new(BrokerChannelKind.ReadOnlyDiscovery, new Uri(host + "/discover"), true, provenance),
             new(emailChannel ? BrokerChannelKind.OptOutEmail : BrokerChannelKind.OptOutForm,
                 emailChannel ? new Uri($"mailto:fixture-contact@workflow-{suffix}.fixture.invalid") : new Uri(host + "/optout"), true, provenance)];
        if (formEmailAlternative && !emailChannel)
            channels.Add(new(BrokerChannelKind.OptOutEmail, new Uri($"mailto:fixture-alternative@workflow-{suffix}.fixture.invalid"), true, provenance));
        var site = new BrokerSite(new("workflow-" + suffix), org, new Uri(host), provenance,
            BrokerCapability.ReadOnlyDiscovery | BrokerCapability.RemovalRequest, "fixture", "1.0",
            new BrokerPolicyMetadata(new Uri(host + "/policy"), 14, 2, true), channels);
        await registry.ImportReviewedAsync(new RegistryImport(existingOrg.HasValue ? [] :
            [new BrokerOrganization(org, "Synthetic Workflow", provenance)], [site]), ct);
        var observedAt = clock.GetUtcNow();
        var observation = new ObservedRecord(Guid.NewGuid(), new ObservedIdentity("Synthetic Workflow", "fixture@example.invalid",
            "+12025550100"), observedAt, observedAt);
        using var pipeline = new DiscoveryPipeline(registry, profiles, new AdapterCatalog([new FixtureBrokerAdapter(
            new Dictionary<FixtureDiscoveryQuery, AdapterResult<DiscoveryBatch>>
            {
                [new(profile.Id, site.Id)] = AdapterResult<DiscoveryBatch>.Success(DiscoveryBatch.Candidates([observation])),
            })]), new DiscoveryRepository(context, protector, clock), clock);
        var run = (await pipeline.RunBatchAsync(owner, profile.Id, [new(Guid.NewGuid(), site.Id)], ct)).Single();
        Assert.AreEqual(DiscoveryRunStatus.Findings, run.Status);
        var result = await new CaseLifecycle(context, clock).AttachAsync(owner, profile.Id, site.Id, observation.Id, ct);
        Assert.IsNotNull(result.Attempt);
        return new(owner, profile.Id, result.Attempt.Value, site.Id, emailChannel ? BrokerChannelKind.OptOutEmail : BrokerChannelKind.OptOutForm, ContactPurpose.InitialRemoval, false);
    }

    internal sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        internal DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
