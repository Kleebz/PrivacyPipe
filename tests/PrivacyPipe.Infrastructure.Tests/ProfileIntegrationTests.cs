using Microsoft.VisualStudio.TestTools.UnitTesting;
using PrivacyPipe.Application.Profiles;
using PrivacyPipe.Domain.Profiles;
using PrivacyPipe.Infrastructure.Profiles;
using PrivacyPipe.Infrastructure.Protection;

namespace PrivacyPipe.Infrastructure.Tests;

[TestClass]
[TestCategory("Integration")]
public sealed class ProfileIntegrationTests
{
    private static ProfileDetails Details(string name) => new(name,
        ["Synthetic Alias"], [new("Fixture City", "US", "100 Synthetic Road", validTo: new DateOnly(2023, 1, 1))],
        "fixture@example.invalid", "+12025550100");

    [TestMethod]
    public async Task ProfilesAreScopedAndRoundTripHistoricalDetails()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        CancellationToken ct = timeout.Token;
        var owner = new OperatorId(Guid.NewGuid());
        var otherOwner = new OperatorId(Guid.NewGuid());
        await using var context = await TestDatabase.OpenVerifiedAsync(ct);
        using var keys = TestProtectionKeys.Create();
        var protector = new AuthenticatedPayloadProtector(keys);
        var service = new ProfileService(new ProfileRepository(context, protector, TimeProvider.System), TimeProvider.System);

        var first = await service.CreateAsync(owner, AuthorizationKind.Self,
            ProfileScope.Discovery | ProfileScope.Removal, true, Details("Fixture One"), ct);
        var second = await service.CreateAsync(owner, AuthorizationKind.AuthorizedPerson,
            ProfileScope.Discovery, true, Details("Fixture Two"), ct);
        var third = await service.CreateAsync(otherOwner, AuthorizationKind.Self,
            ProfileScope.Removal, true, Details("Fixture Three"), ct);

        Assert.AreNotEqual(first.Id, second.Id);
        Assert.IsNull(await service.GetAsync(owner, third.Id, ct));
        Assert.IsNull(await service.GetMetadataAsync(otherOwner, first.Id, ct));
        Assert.IsNull(await service.GetForUseAsync(owner, second.Id, ProfileScope.Removal, ct));
        Assert.HasCount(2, await service.ListAsync(owner, cancellationToken: ct));
        Assert.HasCount(1, await service.ListAsync(otherOwner, cancellationToken: ct));

        var firstLoaded = await service.GetForUseAsync(owner, first.Id, ProfileScope.Discovery, ct);
        var secondLoaded = await service.GetAsync(owner, second.Id, ct);
        Assert.IsNotNull(firstLoaded);
        Assert.IsNotNull(secondLoaded);
        Assert.AreEqual("Fixture One", firstLoaded.Details.FullName);
        Assert.AreEqual("Fixture Two", secondLoaded.Details.FullName);
        Assert.AreEqual("Synthetic Alias", firstLoaded.Details.Aliases[0]);
        Assert.AreEqual(new DateOnly(2023, 1, 1), firstLoaded.Details.Addresses[0].ValidTo);
    }

    [TestMethod]
    public async Task EditConflictAndRevocationAreEnforcedAcrossContexts()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        CancellationToken ct = timeout.Token;
        var owner = new OperatorId(Guid.NewGuid());
        await using var context = await TestDatabase.OpenVerifiedAsync(ct);
        await using var otherContext = await TestDatabase.OpenVerifiedAsync(ct);
        using var keys = TestProtectionKeys.Create();
        var protector = new AuthenticatedPayloadProtector(keys);
        var service = new ProfileService(new ProfileRepository(context, protector, TimeProvider.System), TimeProvider.System);
        var secondService = new ProfileService(new ProfileRepository(otherContext, protector, TimeProvider.System), TimeProvider.System);

        var initial = await service.CreateAsync(owner, AuthorizationKind.Self, ProfileScope.Removal,
            true, Details("Fixture Initial"), ct);
        var edited = await secondService.ReplaceDetailsAsync(owner, initial.Id, initial.Version,
            Details("Fixture Updated"), ct);
        Assert.IsNotNull(edited);
        Assert.AreNotEqual(initial.Version, edited.Version);
        await Assert.ThrowsExactlyAsync<ProfileConflictException>(() => service.ReplaceDetailsAsync(owner,
            initial.Id, initial.Version, Details("Fixture Stale"), ct));
        var loaded = await service.GetAsync(owner, initial.Id, ct);
        Assert.IsNotNull(loaded);
        Assert.AreEqual("Fixture Updated", loaded.Details.FullName);

        Assert.IsNull(await secondService.RevokeAsync(new OperatorId(Guid.NewGuid()), initial.Id, ct));
        var revoked = await secondService.RevokeAsync(owner, initial.Id, ct);
        Assert.IsNotNull(revoked);
        Assert.AreEqual(AuthorizationStatus.Revoked, revoked.Status);
        Assert.IsNull(await service.GetAsync(owner, initial.Id, ct));
        Assert.IsNull(await service.GetForUseAsync(owner, initial.Id, ProfileScope.Removal, ct));
        Assert.IsNull(await service.ReplaceDetailsAsync(owner, initial.Id, edited.Version, Details("Fixture Rejected"), ct));
        var repeated = await service.RevokeAsync(owner, initial.Id, ct);
        Assert.AreEqual(revoked.Version, repeated?.Version);
    }
}
