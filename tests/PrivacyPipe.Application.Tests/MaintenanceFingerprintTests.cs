using Microsoft.VisualStudio.TestTools.UnitTesting;
using PrivacyPipe.Application.Maintenance;

namespace PrivacyPipe.Application.Tests;

[TestClass]
public sealed class MaintenanceFingerprintTests
{
    [TestMethod]
    public void FingerprintsDistinguishVersionsCategoriesAndCuratedLinksAreValidated()
    {
        var key = new MaintenanceFingerprint(new("fictional-org"), "fixture", "1.0", MaintenanceCategory.ChangedProcedure);
        Assert.AreEqual(key.Key, (key with { }).Key);
        Assert.AreNotEqual(key.Key, (key with { AdapterVersion = "1.1" }).Key);
        Assert.AreNotEqual(key.Key, (key with { Category = MaintenanceCategory.Transient }).Key);
        Assert.ThrowsExactly<ArgumentException>(() => new KnownIssueCatalog([new(key.Key, new Uri("https://community.fixture.invalid/issues/1?private=value"))]));
        Assert.ThrowsExactly<ArgumentException>(() => new KnownIssueCatalog([new(key.Key, new Uri("http://community.fixture.invalid/issues/1"))]));
    }
}
