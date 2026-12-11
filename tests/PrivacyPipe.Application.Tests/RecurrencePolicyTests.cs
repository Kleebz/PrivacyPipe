using Microsoft.VisualStudio.TestTools.UnitTesting;
using PrivacyPipe.Application.Monitoring;

namespace PrivacyPipe.Application.Tests;

[TestClass]
public sealed class RecurrencePolicyTests
{
    [TestMethod]
    public void ThresholdsAreStrictAndConfigurable()
    {
        var defaults = new RecurrenceThresholds();
        Assert.AreEqual(RecurrenceFlag.None, defaults.Flag(0));
        Assert.AreEqual(RecurrenceFlag.IncreasedMonitoring, defaults.Flag(1));
        Assert.AreEqual(RecurrenceFlag.Repeated, defaults.Flag(2));
        Assert.AreEqual(RecurrenceFlag.EscalationReview, defaults.Flag(3));
        var configured = new RecurrenceThresholds(4, 6);
        Assert.AreEqual(RecurrenceFlag.IncreasedMonitoring, configured.Flag(3));
        Assert.AreEqual(RecurrenceFlag.Repeated, configured.Flag(4));
        Assert.AreEqual(RecurrenceFlag.EscalationReview, configured.Flag(6));
        Assert.ThrowsExactly<ArgumentException>(() => new RecurrenceThresholds(2, 2));
        Assert.ThrowsExactly<ArgumentException>(() => new RecurrenceThresholds(1, 3));
    }
}
