using System.Security.Cryptography;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PrivacyPipe.Domain.Profiles;
using PrivacyPipe.Infrastructure.Protection;

namespace PrivacyPipe.Infrastructure.Tests;

[TestClass]
public sealed class ProtectionTests
{
    [TestMethod]
    public void AuthenticatedPayloadRoundTripsWithFreshNonceAndBoundScope()
    {
        using var keys = TestProtectionKeys.Create();
        var protector = new AuthenticatedPayloadProtector(keys);
        var owner = new OperatorId(Guid.NewGuid());
        var profile = ProfileId.New();
        byte[] plaintext = Encoding.UTF8.GetBytes("Synthetic private fixture");
        byte[] first = protector.Protect(owner, profile, plaintext);
        byte[] second = protector.Protect(owner, profile, plaintext);

        CollectionAssert.AreEqual(plaintext, protector.Unprotect(owner, profile, first));
        Assert.IsFalse(first.AsSpan().SequenceEqual(second));
        Assert.IsTrue(first.AsSpan().IndexOf(plaintext) < 0);
        Assert.ThrowsExactly<ProtectedStorageException>(() => protector.Unprotect(owner, ProfileId.New(), first));
        Assert.ThrowsExactly<ProtectedStorageException>(() =>
            protector.Unprotect(new OperatorId(Guid.NewGuid()), profile, first));
        Assert.ThrowsExactly<ProtectedStorageException>(() =>
            protector.UnprotectEvidence(owner, profile, profile.Value, first));
    }

    [TestMethod]
    public void TamperedOrPlaintextPayloadsFailClosed()
    {
        using var keys = TestProtectionKeys.Create();
        var protector = new AuthenticatedPayloadProtector(keys);
        var owner = new OperatorId(Guid.NewGuid());
        var profile = ProfileId.New();
        byte[] payload = protector.Protect(owner, profile, "synthetic fixture"u8);
        payload[^1] ^= 0x80;

        var error = Assert.ThrowsExactly<ProtectedStorageException>(() => protector.Unprotect(owner, profile, payload));
        Assert.AreEqual("Protected payload authentication failed.", error.Message);
        Assert.IsNull(error.InnerException);
        Assert.ThrowsExactly<ProtectedStorageException>(() =>
            protector.Unprotect(owner, profile, "unprotected fixture"u8));
    }

    [TestMethod]
    public void KeyVersionRotationReadsOldDataAndMissingKeyFailsClosed()
    {
        byte[] firstKey = RandomNumberGenerator.GetBytes(32);
        byte[] secondKey = RandomNumberGenerator.GetBytes(32);
        try
        {
            using var original = new ProtectionKeyRing(1, new Dictionary<int, byte[]> { [1] = firstKey });
            using var rotated = new ProtectionKeyRing(2, new Dictionary<int, byte[]> { [1] = firstKey, [2] = secondKey });
            using var lost = new ProtectionKeyRing(2, new Dictionary<int, byte[]> { [2] = secondKey });
            var owner = new OperatorId(Guid.NewGuid());
            var profile = ProfileId.New();
            var oldCipher = new AuthenticatedPayloadProtector(original);
            var newCipher = new AuthenticatedPayloadProtector(rotated);
            byte[] older = oldCipher.Protect(owner, profile, "Synthetic old data"u8);
            byte[] newer = newCipher.Protect(owner, profile, "Synthetic new data"u8);

            Assert.AreEqual("Synthetic old data", Encoding.UTF8.GetString(newCipher.Unprotect(owner, profile, older)));
            Assert.AreEqual("Synthetic new data", Encoding.UTF8.GetString(newCipher.Unprotect(owner, profile, newer)));
            Assert.ThrowsExactly<ProtectedStorageException>(() =>
                new AuthenticatedPayloadProtector(lost).Unprotect(owner, profile, older));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(firstKey);
            CryptographicOperations.ZeroMemory(secondKey);
        }
    }

    [TestMethod]
    public void KeyFilesRequireExplicitVersionAndPrivatePermissions()
    {
        Assert.ThrowsExactly<ProtectedStorageException>(() => ProtectionKeyRing.LoadFromDirectory(null, "1"));
        if (OperatingSystem.IsWindows())
        {
            Assert.ThrowsExactly<ProtectedStorageException>(() => ProtectionKeyRing.LoadFromDirectory("unused", "1"));
            return;
        }

        var directory = Directory.CreateTempSubdirectory("privacypipe-keys-");
        string keyFile = Path.Combine(directory.FullName, "key-v1.bin");
        byte[] key = RandomNumberGenerator.GetBytes(32);
        try
        {
            File.SetUnixFileMode(directory.FullName, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            File.WriteAllBytes(keyFile, key);
            File.SetUnixFileMode(keyFile, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead);
            Assert.ThrowsExactly<ProtectedStorageException>(() =>
                ProtectionKeyRing.LoadFromDirectory(directory.FullName, "1"));
            File.SetUnixFileMode(keyFile, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            using var loaded = ProtectionKeyRing.LoadFromDirectory(directory.FullName, "1");
            Assert.AreEqual(1, loaded.ActiveVersion);
            Assert.ThrowsExactly<ProtectedStorageException>(() =>
                ProtectionKeyRing.LoadFromDirectory(directory.FullName, "2"));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
            File.Delete(keyFile);
            directory.Delete();
        }
    }
}
