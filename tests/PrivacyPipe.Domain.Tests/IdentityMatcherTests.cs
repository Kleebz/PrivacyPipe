using Microsoft.VisualStudio.TestTools.UnitTesting;
using PrivacyPipe.Domain.Discovery;
using PrivacyPipe.Domain.Profiles;

namespace PrivacyPipe.Domain.Tests;

[TestClass]
public sealed class IdentityMatcherTests
{
    private static readonly DateTimeOffset Now = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);

    private static Profile ProfileFor(string name = "Fixture Primary", string email = "fixture@example.invalid",
        string phone = "+12025550100", ProfileScope scope = ProfileScope.Discovery)
    {
        var metadata = ProfileMetadata.Authorize(ProfileId.New(), new OperatorId(Guid.NewGuid()),
            AuthorizationKind.Self, scope, true, Now.AddDays(-90), Guid.NewGuid());
        var details = new ProfileDetails(name, ["Fixture Alias"],
            [new ProfileAddress("Fixture City", "US", "100 Synthetic Lane", "Fixture Region", "12345"),
             new ProfileAddress("Former City", "US", "200 Synthetic Lane", "Former Region", "54321",
                new DateOnly(2020, 1, 1), new DateOnly(2024, 1, 1))],
            email, phone);
        return new Profile(metadata, details);
    }

    private static ObservedRecord Record(ObservedIdentity identity, DateTimeOffset? asOf = null,
        DateTimeOffset? observed = null) => new(Guid.NewGuid(), identity, observed ?? Now, asOf ?? Now.AddDays(-1));

    [TestMethod]
    public void SameNameAloneNeverHigh()
    {
        var result = IdentityMatcher.Evaluate(ProfileFor(), Record(new(" fixture  primary ")), Now);
        Assert.AreEqual(MatchOutcome.Ambiguous, result.Outcome);
        Assert.Contains(MatchReason.NameMatch, result.Reasons);
        Assert.Contains(MatchReason.InsufficientCorroboration, result.Reasons);
    }

    [TestMethod]
    public void ExactIndependentFreshSignalsCanBeHigh()
    {
        var result = IdentityMatcher.Evaluate(ProfileFor(),
            Record(new("Fixture Primary", "fixture@EXAMPLE.INVALID", "+1 (202) 555-0100")), Now);
        Assert.AreEqual(MatchOutcome.High, result.Outcome);
        Assert.Contains(MatchReason.EmailMatch, result.Reasons);
        Assert.Contains(MatchReason.PhoneMatch, result.Reasons);
        Assert.Contains(MatchReason.FreshEvidence, result.Reasons);
    }

    [TestMethod]
    public void AliasAndCompleteAddressCanCorroborateWithPhone()
    {
        var result = IdentityMatcher.Evaluate(ProfileFor(), Record(new("Fixture Alias", phone: "+12025550100",
            address: new ObservedAddress("100 synthetic lane", "fixture city", "Fixture Region", "12345", "us"))), Now);
        Assert.AreEqual(MatchOutcome.High, result.Outcome);
        Assert.Contains(MatchReason.AliasMatch, result.Reasons);
        Assert.Contains(MatchReason.AddressMatch, result.Reasons);
    }

    [TestMethod]
    public void ConflictsDowngradeEvenWithOtherMatchingFields()
    {
        var result = IdentityMatcher.Evaluate(ProfileFor(), Record(new("Fixture Primary", "other@example.invalid",
            "+12025550100", new ObservedAddress("100 Synthetic Lane", "Fixture City", "Fixture Region", "12345", "US"))), Now);
        Assert.AreEqual(MatchOutcome.Ambiguous, result.Outcome);
        Assert.Contains(MatchReason.EmailConflict, result.Reasons);
    }

    [TestMethod]
    public void MissingAndMaskedAttributesAreUnavailableNotContradictions()
    {
        var result = IdentityMatcher.Evaluate(ProfileFor(),
            Record(new("Fixture Primary", "f***@example.invalid", "+1202***0100")), Now);
        Assert.AreEqual(MatchOutcome.Ambiguous, result.Outcome);
        Assert.Contains(MatchReason.EmailUnavailable, result.Reasons);
        Assert.Contains(MatchReason.PhoneUnavailable, result.Reasons);
        Assert.DoesNotContain(MatchReason.EmailConflict, result.Reasons);
        var fullWidth = IdentityMatcher.Evaluate(ProfileFor(), Record(new("Fixture Primary", "f＊＊＊@example.invalid")), Now);
        Assert.Contains(MatchReason.EmailUnavailable, fullWidth.Reasons);
    }

    [TestMethod]
    public void StaleUnknownAndFutureEvidenceCannotBeHigh()
    {
        var identity = new ObservedIdentity("Fixture Primary", "fixture@example.invalid", "+12025550100");
        var profile = ProfileFor();
        var stale = IdentityMatcher.Evaluate(profile, Record(identity, Now.AddDays(-31)), Now);
        Assert.AreEqual(MatchOutcome.Ambiguous, stale.Outcome);
        Assert.Contains(MatchReason.StaleEvidence, stale.Reasons);
        var unknown = IdentityMatcher.Evaluate(profile, new ObservedRecord(Guid.NewGuid(), identity, Now, null), Now);
        Assert.AreEqual(MatchOutcome.Ambiguous, unknown.Outcome);
        Assert.Contains(MatchReason.UnknownFreshness, unknown.Reasons);
        var future = IdentityMatcher.Evaluate(profile, Record(identity, Now.AddDays(1), Now.AddDays(1)), Now);
        Assert.AreEqual(MatchOutcome.Ambiguous, future.Outcome);
        Assert.Contains(MatchReason.FutureObservation, future.Reasons);
    }

    [TestMethod]
    public void HistoricalValidityAndPartialAddressesAreNotOverstated()
    {
        var profile = ProfileFor();
        var historical = new ObservedIdentity("Fixture Primary", phone: "+12025550100",
            address: new ObservedAddress("200 Synthetic Lane", "Former City", "Former Region", "54321", "US"));
        var outside = IdentityMatcher.Evaluate(profile, Record(historical), Now);
        Assert.AreEqual(MatchOutcome.Ambiguous, outside.Outcome);
        Assert.Contains(MatchReason.AddressOutsideValidity, outside.Reasons);
        var historicalDate = IdentityMatcher.Evaluate(profile, Record(historical,
            new DateTimeOffset(2023, 1, 1, 0, 0, 0, TimeSpan.Zero)), Now);
        Assert.Contains(MatchReason.HistoricalAddressMatch, historicalDate.Reasons);
        Assert.AreEqual(MatchOutcome.Ambiguous, historicalDate.Outcome);
        var partial = IdentityMatcher.Evaluate(profile, Record(new("Fixture Primary", phone: "+12025550100",
            address: new ObservedAddress(city: "Fixture City", countryCode: "US"))), Now);
        Assert.Contains(MatchReason.AddressUnavailable, partial.Reasons);
        Assert.AreEqual(MatchOutcome.Ambiguous, partial.Outcome);
    }

    [TestMethod]
    public void ComparisonsAreReproducibleScopedAndRedacted()
    {
        var record = Record(new("Fixture Primary", "fixture@example.invalid", "+12025550100"));
        var profile = ProfileFor();
        var first = IdentityMatcher.Evaluate(profile, record, Now);
        var second = IdentityMatcher.Evaluate(profile, record, Now);
        Assert.AreEqual(first.Outcome, second.Outcome);
        CollectionAssert.AreEqual(first.Reasons.ToArray(), second.Reasons.ToArray());
        Assert.DoesNotContain(profile.Details.FullName, first.ToString());
        Assert.DoesNotContain(profile.Details.Email!, first.ToString());
        var unrelated = IdentityMatcher.Evaluate(ProfileFor("Different Fixture", "different@example.invalid",
            "+12025550101"), record, Now);
        Assert.AreEqual(MatchOutcome.NoMatch, unrelated.Outcome);
        Assert.ThrowsExactly<InvalidOperationException>(() =>
            IdentityMatcher.Evaluate(ProfileFor(scope: ProfileScope.Removal), record, Now));
    }
}
