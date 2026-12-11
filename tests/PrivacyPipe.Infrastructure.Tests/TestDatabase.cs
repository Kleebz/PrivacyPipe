using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PrivacyPipe.Infrastructure.Persistence;

namespace PrivacyPipe.Infrastructure.Tests;

internal static class TestDatabase
{
    internal const string Name = "privacypipe_test";
    internal const string Role = "privacypipe_test_app";

    internal static (int Port, string Password) ReadSettings()
    {
        if (!int.TryParse(Environment.GetEnvironmentVariable("PRIVACYPIPE_INTEGRATION_PORT"), out int port) ||
            port is < 1 or > 65535 ||
            Environment.GetEnvironmentVariable("PRIVACYPIPE_INTEGRATION_PASSWORD_FILE") is not { } file ||
            !File.Exists(file))
        {
            throw new InvalidOperationException("Run scripts/test-persistence.sh to provision the disposable test database.");
        }

        return (port, File.ReadAllText(file).TrimEnd('\r', '\n'));
    }

    // Never accept a runtime connection string. Verify the actual database and role
    // before any migration, even if a caller supplies the wrong local port.
    internal static async Task<PrivacyPipeDbContext> OpenVerifiedAsync(CancellationToken cancellationToken, Action<string>? log = null)
    {
        var (port, password) = ReadSettings();
        var options = new DbContextOptionsBuilder<PrivacyPipeDbContext>(LocalDatabase.CreateOptions(port, password, Name, Role));
        if (log is not null)
        {
            options.LogTo(log);
        }

        var context = new PrivacyPipeDbContext(options.Options);
        try
        {
            await context.Database.OpenConnectionAsync(cancellationToken);
            await using var command = context.Database.GetDbConnection().CreateCommand();
            command.CommandText = "SELECT current_database(), current_user";
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            Assert.IsTrue(await reader.ReadAsync(cancellationToken));
            Assert.AreEqual(Name, reader.GetString(0));
            Assert.AreEqual(Role, reader.GetString(1));
            return context;
        }
        catch
        {
            await context.DisposeAsync();
            throw;
        }
    }
}
