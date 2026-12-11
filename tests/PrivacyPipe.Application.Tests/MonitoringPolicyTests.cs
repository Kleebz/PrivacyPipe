using Microsoft.VisualStudio.TestTools.UnitTesting;
using PrivacyPipe.Application.Discovery;
using PrivacyPipe.Application.Monitoring;

namespace PrivacyPipe.Application.Tests;

[TestClass]
public sealed class MonitoringPolicyTests
{
    private static readonly DateTimeOffset Now = new(2026, 6, 1, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid Key = Guid.Parse("00000000-0000-4000-8000-000000000001");

    [TestMethod]
    [DataRow(0, 0, false, 30, ScanCadence.Regular)]
    [DataRow(0, 0, true, 14, ScanCadence.Verification)]
    [DataRow(0, 1, false, 14, ScanCadence.FirstRecurrence)]
    [DataRow(0, 2, false, 7, ScanCadence.RepeatedRecurrence)]
    [DataRow(2, 0, false, 60, ScanCadence.ConsistentlyAbsent)]
    [DataRow(3, 0, false, 90, ScanCadence.ConsistentlyAbsent)]
    public void CadencesHaveStableBoundedJitter(int absence, int recurrences, bool verification, int days, ScanCadence expected)
    {
        var due = MonitoringPolicy.After(Now, 1, absence, recurrences, verification, Key);
        Assert.AreEqual(expected, due.Cadence);
        Assert.IsTrue(due.At >= Now.AddDays(days) && due.At <= Now.AddDays(Math.Min(90, days + 1)));
        Assert.AreEqual(due, MonitoringPolicy.After(Now, 1, absence, recurrences, verification, Key));
        var limited = MonitoringPolicy.After(Now, 120, absence, recurrences, verification, Key);
        Assert.AreEqual(Now.AddDays(120), limited.At);
    }

    [TestMethod]
    public void OnlyExplicitNoRecordCountsAsAbsence()
    {
        foreach (var status in Enum.GetValues<DiscoveryRunStatus>())
            Assert.AreEqual(status == DiscoveryRunStatus.NoRecord ? 3 : 0, MonitoringPolicy.NextAbsenceStreak(3, status));
        Assert.AreEqual(1, MonitoringPolicy.NextAbsenceStreak(0, DiscoveryRunStatus.NoRecord));
        Assert.AreEqual(2, MonitoringPolicy.NextAbsenceStreak(1, DiscoveryRunStatus.NoRecord));
    }
}
