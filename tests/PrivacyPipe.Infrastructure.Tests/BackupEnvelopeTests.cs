using System.Security.Cryptography;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PrivacyPipe.Infrastructure.Recovery;

namespace PrivacyPipe.Infrastructure.Tests;

[TestClass]
public sealed class BackupEnvelopeTests
{
    [TestMethod]
    public void AuthenticatedBackupRejectsWrongKeyPurposeTamperingAndExpiry()
    {
        var now = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        byte[] key = RandomNumberGenerator.GetBytes(32), wrong = RandomNumberGenerator.GetBytes(32);
        byte[] data = "fictional archive test"u8.ToArray();
        try
        {
            var encrypted = BackupEnvelope.Seal(data, key, BackupPurpose.Database, now, new());
            CollectionAssert.AreEqual(data, BackupEnvelope.Open(encrypted, key, BackupPurpose.Database, now.AddDays(29)));
            Assert.ThrowsExactly<CryptographicException>(() => BackupEnvelope.Open(encrypted, key, BackupPurpose.Database, now.AddDays(30)));
            Assert.ThrowsExactly<CryptographicException>(() => BackupEnvelope.Open(encrypted, wrong, BackupPurpose.Database, now));
            Assert.ThrowsExactly<CryptographicException>(() => BackupEnvelope.Open(encrypted, key, BackupPurpose.DeletionManifest, now));
            encrypted[^1] ^= 1;
            Assert.ThrowsExactly<CryptographicException>(() => BackupEnvelope.Open(encrypted, key, BackupPurpose.Database, now));
            var manifest = BackupEnvelope.Seal(data, key, BackupPurpose.DeletionManifest, now, new());
            CollectionAssert.AreEqual(data, BackupEnvelope.Open(manifest, key, BackupPurpose.DeletionManifest, now.AddYears(1)));
        }
        finally { CryptographicOperations.ZeroMemory(key); CryptographicOperations.ZeroMemory(wrong); }
    }
}
