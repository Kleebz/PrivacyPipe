using System.Security.Cryptography;
using PrivacyPipe.Infrastructure.Protection;

namespace PrivacyPipe.Infrastructure.Tests;

internal static class TestProtectionKeys
{
    internal static ProtectionKeyRing Create(int version = 1)
    {
        byte[] key = RandomNumberGenerator.GetBytes(32);
        try
        {
            return new ProtectionKeyRing(version, new Dictionary<int, byte[]> { [version] = key });
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    }
}
