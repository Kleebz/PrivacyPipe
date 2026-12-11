using System.Globalization;
using System.Security.Cryptography;

namespace PrivacyPipe.Infrastructure.Protection;

/// <summary>
/// Versioned AES-256 keys held outside database storage. No default key or plaintext mode.
/// </summary>
public sealed class ProtectionKeyRing : IDisposable
{
    private readonly Dictionary<int, byte[]> keys;
    private bool disposed;

    public ProtectionKeyRing(int activeVersion, IReadOnlyDictionary<int, byte[]> suppliedKeys)
    {
        ArgumentNullException.ThrowIfNull(suppliedKeys);
        if (activeVersion < 1 || !suppliedKeys.ContainsKey(activeVersion) ||
            suppliedKeys.Any(key => key.Key < 1 || key.Value is not { Length: 32 }))
        {
            throw new ProtectedStorageException("Protection keys are missing or invalid.");
        }

        ActiveVersion = activeVersion;
        keys = suppliedKeys.ToDictionary(pair => pair.Key, pair => pair.Value.ToArray());
    }

    public int ActiveVersion { get; }

    internal ReadOnlySpan<byte> GetKey(int version)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (!keys.TryGetValue(version, out var key))
        {
            throw new ProtectedStorageException("The required protection key version is unavailable.");
        }

        return key;
    }

    public static ProtectionKeyRing LoadFromDirectory(string? directory, string? activeVersion)
    {
        if (string.IsNullOrWhiteSpace(directory) ||
            !int.TryParse(activeVersion, NumberStyles.None, CultureInfo.InvariantCulture, out int version) ||
            version < 1)
        {
            throw new ProtectedStorageException("Configure the protection key directory and active key version.");
        }

        var loaded = new Dictionary<int, byte[]>();
        try
        {
            // The initial deployment is Linux. Do not silently skip file-permission enforcement.
            if (OperatingSystem.IsWindows())
            {
                throw new ProtectedStorageException("Protection key file permissions require a supported Unix host.");
            }

            RequirePrivate(directory);
            foreach (string file in Directory.EnumerateFiles(directory, "key-v*.bin"))
            {
                string name = Path.GetFileNameWithoutExtension(file);
                if (!int.TryParse(name.AsSpan(5), NumberStyles.None, CultureInfo.InvariantCulture, out int keyVersion) ||
                    keyVersion < 1 || loaded.ContainsKey(keyVersion))
                {
                    throw new ProtectedStorageException("Protection key filenames are invalid.");
                }

                RequirePrivate(file);
                using var stream = File.OpenRead(file);
                if (stream.Length != 32)
                {
                    throw new ProtectedStorageException("Protection key files must contain exactly 32 bytes.");
                }

                var key = new byte[32];
                try
                {
                    stream.ReadExactly(key);
                    loaded.Add(keyVersion, key);
                }
                catch
                {
                    CryptographicOperations.ZeroMemory(key);
                    throw;
                }
            }

            return new ProtectionKeyRing(version, loaded);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            throw new ProtectedStorageException("Could not load protected key files.");
        }
        finally
        {
            foreach (var key in loaded.Values)
            {
                CryptographicOperations.ZeroMemory(key);
            }
        }
    }

    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    private static void RequirePrivate(string path)
    {
        const UnixFileMode others = UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute |
            UnixFileMode.OtherRead | UnixFileMode.OtherWrite | UnixFileMode.OtherExecute;
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0 ||
            (File.GetUnixFileMode(path) & others) != 0)
        {
            throw new ProtectedStorageException("Protection key directory and files must be private and not symbolic links.");
        }
    }

    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        foreach (var key in keys.Values)
        {
            CryptographicOperations.ZeroMemory(key);
        }

        keys.Clear();
        disposed = true;
    }
}

public sealed class ProtectedStorageException(string message) : Exception(message);
