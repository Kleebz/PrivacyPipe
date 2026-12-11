using Microsoft.VisualStudio.TestTools.UnitTesting;
using PrivacyPipe.Domain.Cases;
using PrivacyPipe.Domain.Evidence;

namespace PrivacyPipe.Domain.Tests;

[TestClass]
public sealed class AttemptStateTests
{
    [TestMethod]
    public void InvalidTransitionsAndUnknownDeliveryAreFailClosed()
    {
        var now = DateTimeOffset.UnixEpoch;
        var initial = AttemptState.Create(now);
        Assert.ThrowsExactly<InvalidOperationException>(() => initial.Advance(AttemptStatus.Submitting, AttemptOutcome.None, null, now));
        Assert.ThrowsExactly<InvalidOperationException>(() => initial.Advance(AttemptStatus.Closed, AttemptOutcome.Removed, EvidenceId.New(), now));
        var state = initial.Advance(AttemptStatus.PolicyChecked, AttemptOutcome.None, null, now)
            .Advance(AttemptStatus.Prepared, AttemptOutcome.None, null, now)
            .Advance(AttemptStatus.Submitting, AttemptOutcome.None, null, now)
            .Advance(AttemptStatus.DeliveryUnknown, AttemptOutcome.None, null, now);
        Assert.ThrowsExactly<InvalidOperationException>(() => state.Advance(AttemptStatus.Submitting, AttemptOutcome.None, null, now));
        Assert.ThrowsExactly<InvalidOperationException>(() => state.Advance(AttemptStatus.AwaitingResponse, AttemptOutcome.None, null, now));
        Assert.ThrowsExactly<InvalidOperationException>(() => state.Advance(AttemptStatus.Closed, AttemptOutcome.Cancelled, null, now));
        var closed = state.Advance(AttemptStatus.AwaitingResponse, AttemptOutcome.None, EvidenceId.New(), now)
            .Advance(AttemptStatus.Closed, AttemptOutcome.NoRecord, EvidenceId.New(), now);
        Assert.IsFalse(closed.CountsAsRemoval);
        Assert.AreEqual(VerificationStatus.NotChecked, closed.Verification);
        Assert.ThrowsExactly<InvalidOperationException>(() => closed.Advance(AttemptStatus.Created, AttemptOutcome.None, null, now));
        var verified = closed.Verify(VerificationStatus.ObservedAbsent, EvidenceId.New(), now.AddDays(1));
        Assert.AreEqual(AttemptOutcome.NoRecord, verified.Outcome);
        Assert.IsFalse(verified.CountsAsRemoval);
    }
}
