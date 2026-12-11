using Microsoft.VisualStudio.TestTools.UnitTesting;
using PrivacyPipe.Application.Notifications;

namespace PrivacyPipe.Application.Tests;

[TestClass]
public sealed class NotificationCalendarTests
{
    [TestMethod]
    public void LocalDueSlotIsStableAcrossRepeatedDstHourAndSkippedLocalTime()
    {
        var fall = new NotificationSettings(true, "digest@operator.fixture.invalid", "America/New_York", new(1, 30), DayOfWeek.Sunday);
        var first = NotificationCalendar.Due(new(2026, 11, 1, 5, 30, 0, TimeSpan.Zero), fall);
        var second = NotificationCalendar.Due(new(2026, 11, 1, 6, 30, 0, TimeSpan.Zero), fall);
        CollectionAssert.AreEqual(first.ToArray(), second.ToArray());
        Assert.AreEqual(2, first.Count);

        var spring = new NotificationSettings(true, "digest@operator.fixture.invalid", "America/New_York", new(2, 30), DayOfWeek.Sunday);
        Assert.IsEmpty(NotificationCalendar.Due(new(2026, 3, 8, 6, 59, 0, TimeSpan.Zero), spring));
        Assert.AreEqual(2, NotificationCalendar.Due(new(2026, 3, 8, 7, 0, 0, TimeSpan.Zero), spring).Count);
    }

    [TestMethod]
    public void InvalidOrMissingChannelDoesNotSchedule()
    {
        Assert.IsEmpty(NotificationCalendar.Due(DateTimeOffset.UtcNow, new(false, null, "UTC", new(9, 0), DayOfWeek.Monday)));
        Assert.IsEmpty(NotificationCalendar.Due(DateTimeOffset.UtcNow, new(true, null, "UTC", new(9, 0), DayOfWeek.Monday)));
        Assert.ThrowsExactly<ArgumentException>(() => new NotificationSettings(true, "invalid", "UTC", new(9, 0), DayOfWeek.Monday));
        Assert.ThrowsExactly<ArgumentException>(() => new NotificationSettings(true, "digest@operator.fixture.invalid", "Not/AZone", new(9, 0), DayOfWeek.Monday));
    }
}
