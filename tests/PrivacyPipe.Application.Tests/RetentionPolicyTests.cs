using Microsoft.VisualStudio.TestTools.UnitTesting;
using PrivacyPipe.Application.Retention;

namespace PrivacyPipe.Application.Tests;

[TestClass]
public sealed class RetentionPolicyTests
{
    private static readonly DateTimeOffset Created = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [TestMethod]
    [DataRow(RetentionClass.RawDiscovery, 90)]
    [DataRow(RetentionClass.DebugLog, 30)]
    [DataRow(RetentionClass.Screenshot, 7)]
    [DataRow(RetentionClass.EncryptedBackup, 30)]
    [DataRow(RetentionClass.TemporaryIdentityDocument, 7)]
    public void ExpiryHasExactBoundaryAndHold(RetentionClass category, int days)
    {
        var policy = new RetentionSettings();
        Assert.AreEqual(Created.AddDays(days), RetentionPolicy.ExpiresAt(category, Created, policy));
        Assert.IsFalse(RetentionPolicy.IsExpired(category, Created, Created.AddDays(days).AddTicks(-1), policy));
        Assert.IsTrue(RetentionPolicy.IsExpired(category, Created, Created.AddDays(days), policy));
        Assert.IsFalse(RetentionPolicy.IsExpired(category, Created, Created.AddDays(days + 1), policy, onHold: true));
    }

    [TestMethod]
    public void CompletionExpiresTemporaryMaterialAndMinimizedHistoryIsRetained()
    {
        var policy = new RetentionSettings(3, 14);
        Assert.AreEqual(Created.AddDays(3), RetentionPolicy.ExpiresAt(RetentionClass.Screenshot, Created, policy));
        Assert.AreEqual(Created.AddDays(14), RetentionPolicy.ExpiresAt(RetentionClass.EncryptedBackup, Created, policy));
        Assert.IsTrue(RetentionPolicy.IsExpired(RetentionClass.TemporaryIdentityDocument, Created, Created.AddHours(2), policy,
            purposeCompletedAt: Created.AddHours(2)));
        Assert.IsNull(RetentionPolicy.ExpiresAt(RetentionClass.MinimizedHistory, Created, policy));
        Assert.IsNull(RetentionPolicy.ExpiresAt(RetentionClass.ProtectedCorrespondence, Created, policy));
        Assert.ThrowsExactly<ArgumentException>(() => new RetentionSettings(0, 30));
    }
}
