using System.Security.Cryptography;

namespace PrivacyPipe.Api.Auth;

internal sealed class LocalCredentials : IDisposable
{
    internal const string OperatorRole = "Operator";
    internal const string ServiceRole = "Service";
    internal const string McpRole = "McpRead";
    private readonly Credential? mcpCredential;
    internal Guid? McpProfile { get; }
    internal Guid OperatorId => operatorCredential.Id;
    private readonly Credential operatorCredential;
    private readonly Credential? serviceCredential;

    private LocalCredentials(Credential operatorCredential, Credential? serviceCredential, Credential? mcpCredential, Guid? mcpProfile)
    {
        this.operatorCredential = operatorCredential;
        this.serviceCredential = serviceCredential;
        this.mcpCredential = mcpCredential;
        McpProfile = mcpProfile;
    }

    internal static LocalCredentials Load(IConfiguration configuration)
    {
        var primary = ReadCredential(configuration["PRIVACYPIPE_OPERATOR_ID"],
            configuration["PRIVACYPIPE_OPERATOR_TOKEN_FILE"], OperatorRole);
        Credential? service = null;
        Credential? mcp = null;
        try
        {
            string? serviceId = configuration["PRIVACYPIPE_SERVICE_ID"];
            string? serviceFile = configuration["PRIVACYPIPE_SERVICE_TOKEN_FILE"];
            if (serviceId is not null || serviceFile is not null)
            {
                service = ReadCredential(serviceId, serviceFile, ServiceRole);
                if (primary.Id == service.Id || CryptographicOperations.FixedTimeEquals(primary.Hash, service.Hash))
                {
                    throw new ApiConfigurationException("Operator and service identities and credentials must be distinct.");
                }
            }

            var mcpId = configuration["PRIVACYPIPE_MCP_ID"];
            var mcpFile = configuration["PRIVACYPIPE_MCP_TOKEN_FILE"];
            var profile = configuration["PRIVACYPIPE_MCP_PROFILE_ID"];
            Guid? scope = null;
            if (mcpId is not null || mcpFile is not null || profile is not null)
            {
                mcp = ReadCredential(mcpId, mcpFile, McpRole);
                if (!Guid.TryParse(profile, out var id) || id == Guid.Empty || mcp.Id == primary.Id || mcp.Id == service?.Id ||
                    CryptographicOperations.FixedTimeEquals(primary.Hash, mcp.Hash) ||
                    (service is not null && CryptographicOperations.FixedTimeEquals(service.Hash, mcp.Hash)))
                    throw new ApiConfigurationException("MCP requires distinct credentials and an explicit profile scope.");
                scope = id;
            }
            return new LocalCredentials(primary, service, mcp, scope);
        }
        catch
        {
            CryptographicOperations.ZeroMemory(primary.Hash);
            if (service is not null)
            {
                CryptographicOperations.ZeroMemory(service.Hash);
            }

            if (mcp is not null) CryptographicOperations.ZeroMemory(mcp.Hash);
            throw;
        }
    }

    internal (Guid Id, string Role)? Authenticate(string? token)
    {
        if (token is not { Length: 64 })
        {
            return null;
        }

        Span<byte> tokenBytes = stackalloc byte[64];
        Span<byte> hash = stackalloc byte[32];
        try
        {
            for (int i = 0; i < token.Length; i++)
            {
                if (!char.IsAsciiHexDigit(token[i]))
                {
                    return null;
                }

                tokenBytes[i] = (byte)token[i];
            }

            SHA256.HashData(tokenBytes, hash);
            bool isOperator = CryptographicOperations.FixedTimeEquals(hash, operatorCredential.Hash);
            bool isService = serviceCredential is not null &&
                CryptographicOperations.FixedTimeEquals(hash, serviceCredential.Hash);
            if (isOperator)
            {
                return (operatorCredential.Id, OperatorRole);
            }

            if (isService) return (serviceCredential!.Id, ServiceRole);
            return mcpCredential is not null && CryptographicOperations.FixedTimeEquals(hash, mcpCredential.Hash)
                ? (mcpCredential.Id, McpRole) : null;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(tokenBytes);
            CryptographicOperations.ZeroMemory(hash);
        }
    }

    private static Credential ReadCredential(string? id, string? path, string role)
    {
        if (!Guid.TryParse(id, out Guid identity) || identity == Guid.Empty || string.IsNullOrWhiteSpace(path))
        {
            throw new ApiConfigurationException($"Configure an explicit {role.ToLowerInvariant()} identifier and token file.");
        }

        if (OperatingSystem.IsWindows())
        {
            throw new ApiConfigurationException("Credential file permissions require a supported Unix host.");
        }

        try
        {
            RequirePrivate(path);
            var parent = Path.GetDirectoryName(Path.GetFullPath(path));
            RequirePrivate(parent!);
            using var stream = File.OpenRead(path);
            if (stream.Length is < 64 or > 66)
            {
                throw new ApiConfigurationException("Token files must contain a 64-character hexadecimal token.");
            }

            byte[] bytes = new byte[stream.Length];
            try
            {
                stream.ReadExactly(bytes);
                int length = bytes.Length;
                while (length > 0 && (bytes[length - 1] == (byte)'\n' || bytes[length - 1] == (byte)'\r'))
                {
                    length--;
                }

                if (length != 64 || bytes.Take(length).Any(value => !char.IsAsciiHexDigit((char)value)))
                {
                    throw new ApiConfigurationException("Token files must contain a 64-character hexadecimal token.");
                }

                return new Credential(identity, SHA256.HashData(bytes.AsSpan(0, length)));
            }
            finally
            {
                CryptographicOperations.ZeroMemory(bytes);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            throw new ApiConfigurationException("Could not load a protected token file.");
        }
    }

    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    internal static void RequirePrivate(string path)
    {
        const UnixFileMode others = UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute |
            UnixFileMode.OtherRead | UnixFileMode.OtherWrite | UnixFileMode.OtherExecute;
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0 ||
            (File.GetUnixFileMode(path) & others) != 0)
        {
            throw new ApiConfigurationException("Token files and directories must be private and not symbolic links.");
        }
    }

    public void Dispose()
    {
        CryptographicOperations.ZeroMemory(operatorCredential.Hash);
        if (mcpCredential is not null) CryptographicOperations.ZeroMemory(mcpCredential.Hash);
        if (serviceCredential is not null)
        {
            CryptographicOperations.ZeroMemory(serviceCredential.Hash);
        }
    }

    private sealed record Credential(Guid Id, byte[] Hash);
}

internal sealed class ApiConfigurationException(string message) : Exception(message);
