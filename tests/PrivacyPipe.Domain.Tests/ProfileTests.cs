using Microsoft.VisualStudio.TestTools.UnitTesting;
using PrivacyPipe.Domain.Profiles;

[assembly: Parallelize(Scope = ExecutionScope.MethodLevel)]

namespace PrivacyPipe.Domain.Tests;

[TestClass]
public sealed class ProfileTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [TestMethod]
    public void DetailsValidateAndCopyCollections()
    {
        string[] aliases = ["Fixture Alternate"];
        ProfileAddress[] addresses = [new("Fixture City", "us", "100 Synthetic Lane",
            validFrom: new DateOnly(2022, 1, 1), validTo: new DateOnly(2023, 1, 1))];
        var details = new ProfileDetails(" Fixture Primary ", aliases, addresses, "fixture@example.invalid", "+12025550100");
        aliases[0] = "Changed";
        addresses[0] = new("Other City", "CA");

        Assert.AreEqual("Fixture Primary", details.FullName);
        Assert.AreEqual("Fixture Alternate", details.Aliases[0]);
        Assert.AreEqual("Fixture City", details.Addresses[0].City);
        Assert.AreEqual("US", details.Addresses[0].CountryCode);
        Assert.DoesNotContain(details.FullName, details.ToString());
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("  ")]
    [DataRow("Name\nInjected")]
    public void InvalidNamesAreRejected(string value)
    {
        Assert.ThrowsExactly<ArgumentException>(() => new ProfileDetails(value));
    }

    [TestMethod]
    public void InvalidContactAliasesAndAddressesAreRejected()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new ProfileDetails("Fixture", ["Fixture"]));
        Assert.ThrowsExactly<ArgumentException>(() => new ProfileDetails("Fixture", ["Alternate", "alternate"]));
        Assert.ThrowsExactly<ArgumentException>(() => new ProfileDetails("Fixture", email: "not-an-email"));
        Assert.ThrowsExactly<ArgumentException>(() => new ProfileDetails("Fixture", phone: "12345"));
        Assert.ThrowsExactly<ArgumentException>(() => new ProfileDetails("Fixture", phone: "+01234567"));
        Assert.ThrowsExactly<ArgumentException>(() => new ProfileAddress("Fixture City", "XYZ"));
        Assert.ThrowsExactly<ArgumentException>(() => new ProfileAddress("Fixture City", "US",
            validFrom: new DateOnly(2025, 1, 1), validTo: new DateOnly(2024, 1, 1)));
    }

    [TestMethod]
    public void AuthorizationMustBeExplicitAndScopeMustBeKnown()
    {
        var id = ProfileId.New();
        var owner = new OperatorId(Guid.NewGuid());
        Assert.ThrowsExactly<ArgumentException>(() => ProfileMetadata.Authorize(id, owner,
            AuthorizationKind.AuthorizedPerson, ProfileScope.Removal, false, Now, Guid.NewGuid()));
        Assert.ThrowsExactly<ArgumentException>(() => ProfileMetadata.Authorize(id, owner,
            AuthorizationKind.Self, ProfileScope.None, true, Now, Guid.NewGuid()));
        Assert.ThrowsExactly<ArgumentException>(() => ProfileMetadata.Authorize(id, owner,
            AuthorizationKind.Self, (ProfileScope)128, true, Now, Guid.NewGuid()));
        Assert.ThrowsExactly<ArgumentException>(() => ProfileMetadata.Authorize(id, owner,
            (AuthorizationKind)99, ProfileScope.Discovery, true, Now, Guid.NewGuid()));

        var meta = ProfileMetadata.Authorize(id, owner, AuthorizationKind.AuthorizedPerson,
            ProfileScope.Discovery | ProfileScope.Monitoring, true, Now, Guid.NewGuid());
        Assert.IsTrue(meta.Allows(ProfileScope.Monitoring));
        Assert.IsFalse(meta.Allows(ProfileScope.Removal));
        Assert.AreEqual(AuthorizationStatus.Active, meta.Status);
    }

    [TestMethod]
    public void RevocationPreventsUseAndEditing()
    {
        DateTimeOffset revokedAt = Now.AddDays(1);
        var revoked = new ProfileMetadata(ProfileId.New(), new OperatorId(Guid.NewGuid()),
            AuthorizationKind.Self, ProfileScope.Discovery | ProfileScope.Removal, Now, revokedAt,
            revokedAt, Guid.NewGuid());

        Assert.AreEqual(AuthorizationStatus.Revoked, revoked.Status);
        Assert.IsFalse(revoked.Allows(ProfileScope.Discovery));
        Assert.ThrowsExactly<InvalidOperationException>(() => revoked.Edit(revokedAt, Guid.NewGuid()));
        Assert.ThrowsExactly<InvalidOperationException>(() => new Profile(revoked, new ProfileDetails("Fixture")));
    }
}
