using Microsoft.EntityFrameworkCore;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PrivacyPipe.Infrastructure.Persistence;

namespace PrivacyPipe.Infrastructure.Tests;

[TestClass]
[TestCategory("Integration")]
public sealed class PersistenceIntegrationTests
{
    private const string TestDatabase = "privacypipe_test";
    private const string TestRole = "privacypipe_test_app";

    [TestMethod]
    public async Task FreshMigrationAndRepeatStartup()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await using (var context = await OpenVerifiedTestDatabaseAsync(timeout.Token))
        {
            Assert.IsEmpty(await context.Database.GetAppliedMigrationsAsync(timeout.Token));
            await DatabaseMigration.ApplyAsync(context, timeout.Token);
            Assert.HasCount(1, await context.Database.GetAppliedMigrationsAsync(timeout.Token));
        }

        await using var restartedContext = await OpenVerifiedTestDatabaseAsync(timeout.Token);
        await DatabaseMigration.ApplyAsync(restartedContext, timeout.Token);
        Assert.HasCount(1, await restartedContext.Database.GetAppliedMigrationsAsync(timeout.Token));
    }

    [TestMethod]
    [TestCategory("AfterRestart")]
    public async Task MigrationHistorySurvivesDatabaseRestart()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await using var context = await OpenVerifiedTestDatabaseAsync(timeout.Token);
        Assert.HasCount(1, await context.Database.GetAppliedMigrationsAsync(timeout.Token));
        await DatabaseMigration.ApplyAsync(context, timeout.Token);
        Assert.HasCount(1, await context.Database.GetAppliedMigrationsAsync(timeout.Token));
    }

    [TestMethod]
    public async Task AppRoleIsRestricted()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await using var context = await OpenVerifiedTestDatabaseAsync(timeout.Token);
        await using var command = context.Database.GetDbConnection().CreateCommand();
        command.CommandText = """
            SELECT rolsuper, rolcreatedb, rolcreaterole, rolreplication, rolbypassrls,
                   has_database_privilege(current_user, 'postgres', 'CONNECT'),
                   has_schema_privilege(current_user, 'privacypipe', 'CREATE'),
                   EXISTS (SELECT 1 FROM pg_database WHERE datname = 'privacypipe')
            FROM pg_roles WHERE rolname = current_user
            """;
        await using var reader = await command.ExecuteReaderAsync(timeout.Token);
        Assert.IsTrue(await reader.ReadAsync(timeout.Token));

        for (int i = 0; i < 6; i++)
        {
            Assert.IsFalse(reader.GetBoolean(i), $"Unexpected role privilege at index {i}.");
        }

        Assert.IsTrue(reader.GetBoolean(6), "App must be able to create its own schema objects.");
        Assert.IsFalse(reader.GetBoolean(7), "Runtime database must not exist in the test instance.");
    }

    [TestMethod]
    public async Task IncorrectCredentialsProduceClearRedactedFailure()
    {
        var (port, _) = ReadTestSettings();
        const string wrongPassword = "synthetic-wrong-password";
        await using var context = new PrivacyPipeDbContext(
            LocalDatabase.CreateOptions(port, wrongPassword, TestDatabase, TestRole));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var error = await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            () => DatabaseMigration.ApplyAsync(context, timeout.Token));

        StringAssert.Contains(error.Message, "Could not connect to the PostgreSQL database");
        Assert.DoesNotContain(wrongPassword, error.ToString());
        Assert.IsNull(error.InnerException, "Provider details must not leak into startup errors.");
    }

    private static (int Port, string Password) ReadTestSettings()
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
    private static async Task<PrivacyPipeDbContext> OpenVerifiedTestDatabaseAsync(CancellationToken cancellationToken)
    {
        var (port, password) = ReadTestSettings();
        var context = new PrivacyPipeDbContext(LocalDatabase.CreateOptions(port, password, TestDatabase, TestRole));
        try
        {
            await context.Database.OpenConnectionAsync(cancellationToken);
            await using var command = context.Database.GetDbConnection().CreateCommand();
            command.CommandText = "SELECT current_database(), current_user";
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            Assert.IsTrue(await reader.ReadAsync(cancellationToken));
            Assert.AreEqual(TestDatabase, reader.GetString(0));
            Assert.AreEqual(TestRole, reader.GetString(1));
            return context;
        }
        catch
        {
            await context.DisposeAsync();
            throw;
        }
    }
}
