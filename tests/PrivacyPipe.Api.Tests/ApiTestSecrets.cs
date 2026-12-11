using System.Security.Cryptography;
using Microsoft.Extensions.Configuration;

namespace PrivacyPipe.Api.Tests;

internal sealed class ApiTestSecrets : IDisposable
{
    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("privacy-pipe-api-fixture-");
    internal Guid OperatorId { get; } = Guid.NewGuid();
    internal Guid ServiceId { get; } = Guid.NewGuid();
    internal string OperatorToken { get; } = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
    internal string ServiceToken { get; } = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
    internal Dictionary<string, string?> Settings { get; }

    internal ApiTestSecrets()
    {
        if (OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("This test fixture requires Unix permissions.");
        }

        File.SetUnixFileMode(directory.FullName, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        string operatorFile = Write("operator.token", OperatorToken);
        string serviceFile = Write("service.token", ServiceToken);
        string keyDirectory = Path.Combine(directory.FullName, "keys");
        Directory.CreateDirectory(keyDirectory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        string keyFile = Path.Combine(keyDirectory, "key-v1.bin");
        byte[] key = RandomNumberGenerator.GetBytes(32);
        try
        {
            File.WriteAllBytes(keyFile, key);
            File.SetUnixFileMode(keyFile, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }

        Settings = new()
        {
            ["PRIVACYPIPE_OPERATOR_ID"] = OperatorId.ToString(),
            ["PRIVACYPIPE_OPERATOR_TOKEN_FILE"] = operatorFile,
            ["PRIVACYPIPE_SERVICE_ID"] = ServiceId.ToString(),
            ["PRIVACYPIPE_SERVICE_TOKEN_FILE"] = serviceFile,
            ["PRIVACYPIPE_KEY_DIRECTORY"] = keyDirectory,
            ["PRIVACYPIPE_ACTIVE_KEY_VERSION"] = "1",
            ["PRIVACYPIPE_API_PORT"] = "0",
            ["PRIVACYPIPE_DRY_RUN"] = "true",
        };
    }

    internal PrivacyPipe.Infrastructure.Recovery.ProtectedDeletionManifestFile EnableManifest()
    {
        if (OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        string manifestDirectory = Path.Combine(directory.FullName, "markers");
        Directory.CreateDirectory(manifestDirectory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        string keyFile = Path.Combine(directory.FullName, "manifest.key");
        byte[] key = RandomNumberGenerator.GetBytes(32);
        try
        {
            File.WriteAllBytes(keyFile, key);
            File.SetUnixFileMode(keyFile, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
        finally { CryptographicOperations.ZeroMemory(key); }
        Settings["PRIVACYPIPE_DELETION_MANIFEST_DIRECTORY"] = manifestDirectory;
        Settings["PRIVACYPIPE_DELETION_MANIFEST_KEY_FILE"] = keyFile;
        return new(manifestDirectory, keyFile);
    }

    internal string EnableMcp(Guid profile)
    {
        if (OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        string token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        Settings["PRIVACYPIPE_MCP_ID"] = Guid.NewGuid().ToString();
        Settings["PRIVACYPIPE_MCP_TOKEN_FILE"] = Write("mcp.token", token);
        Settings["PRIVACYPIPE_MCP_PROFILE_ID"] = profile.ToString();
        return token;
    }

    internal IConfiguration Configuration() => new ConfigurationBuilder().AddInMemoryCollection(Settings).Build();

    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    private string Write(string name, string token)
    {
        string file = Path.Combine(directory.FullName, name);
        File.WriteAllText(file, token);
        File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        return file;
    }

    public void Dispose() { if (Directory.Exists(directory.FullName)) directory.Delete(recursive: true); }
}
