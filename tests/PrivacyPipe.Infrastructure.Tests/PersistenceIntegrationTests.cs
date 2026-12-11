using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PrivacyPipe.Infrastructure.Persistence;

namespace PrivacyPipe.Infrastructure.Tests;

[TestClass]
[TestCategory("Integration")]
public sealed class PersistenceIntegrationTests
{
    [TestMethod]
    [TestCategory("MigrationSetup")]
    public async Task FreshMigrationAndRepeatStartup()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await using (var context = await TestDatabase.OpenVerifiedAsync(timeout.Token))
        {
            Assert.IsEmpty(await context.Database.GetAppliedMigrationsAsync(timeout.Token));
            string[] migrations = context.Database.GetMigrations().ToArray();
            for (int i = 0; i < migrations.Length - 1; i++)
            {
                await context.Database.GetService<IMigrator>().MigrateAsync(migrations[i], timeout.Token);
                Assert.HasCount(i + 1, await context.Database.GetAppliedMigrationsAsync(timeout.Token));
            }

            await DatabaseMigration.ApplyAsync(context, timeout.Token);
            CollectionAssert.AreEqual(context.Database.GetMigrations().ToArray(),
                (await context.Database.GetAppliedMigrationsAsync(timeout.Token)).ToArray());
        }

        await using var restartedContext = await TestDatabase.OpenVerifiedAsync(timeout.Token);
        await DatabaseMigration.ApplyAsync(restartedContext, timeout.Token);
        CollectionAssert.AreEqual(restartedContext.Database.GetMigrations().ToArray(),
            (await restartedContext.Database.GetAppliedMigrationsAsync(timeout.Token)).ToArray());
    }

    [TestMethod]
    [TestCategory("AfterRestart")]
    public async Task MigrationHistorySurvivesDatabaseRestart()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await using var context = await TestDatabase.OpenVerifiedAsync(timeout.Token);
        CollectionAssert.AreEqual(context.Database.GetMigrations().ToArray(),
            (await context.Database.GetAppliedMigrationsAsync(timeout.Token)).ToArray());
        await DatabaseMigration.ApplyAsync(context, timeout.Token);
        CollectionAssert.AreEqual(context.Database.GetMigrations().ToArray(),
            (await context.Database.GetAppliedMigrationsAsync(timeout.Token)).ToArray());
    }

    [TestMethod]
    public async Task AppRoleIsRestricted()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await using var context = await TestDatabase.OpenVerifiedAsync(timeout.Token);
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
        var (port, _) = TestDatabase.ReadSettings();
        string wrongPassword = Guid.NewGuid().ToString("N"); // Random deliberately incorrect fixture credential.
        await using var context = new PrivacyPipeDbContext(
            LocalDatabase.CreateOptions(port, wrongPassword, TestDatabase.Name, TestDatabase.Role));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var error = await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            () => DatabaseMigration.ApplyAsync(context, timeout.Token));

        StringAssert.Contains(error.Message, "Could not connect to the PostgreSQL database");
        Assert.DoesNotContain(wrongPassword, error.ToString());
        Assert.IsNull(error.InnerException, "Provider details must not leak into startup errors.");
    }

}
