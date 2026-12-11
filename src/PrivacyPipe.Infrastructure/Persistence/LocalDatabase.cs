using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace PrivacyPipe.Infrastructure.Persistence;

/// <summary>
/// Builds bounded, localhost-only development connections without logging secrets.
/// </summary>
public static class LocalDatabase
{
    public const string DatabaseName = "privacypipe";
    public const string AppRole = "privacypipe_app";

    public static DbContextOptions<PrivacyPipeDbContext> CreateOptions(
        int port, string password, string database = DatabaseName, string role = AppRole)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(port, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(port, 65535);

        if (string.IsNullOrWhiteSpace(password))
        {
            throw new InvalidOperationException("A PostgreSQL application password is required.");
        }

        var connection = new NpgsqlConnectionStringBuilder
        {
            Host = "127.0.0.1",
            Port = port,
            Database = database,
            Username = role,
            Password = password,
            SslMode = SslMode.Disable, // Local development only; remote access requires TLS.
            Timeout = 5,
            CommandTimeout = 30,
            IncludeErrorDetail = false,
            LogParameters = false,
            PersistSecurityInfo = false,
        };

        return new DbContextOptionsBuilder<PrivacyPipeDbContext>()
            .UseNpgsql(connection.ConnectionString, options =>
                options.MigrationsHistoryTable("__EFMigrationsHistory", "privacypipe"))
            .EnableSensitiveDataLogging(false)
            .Options;
    }
}
