using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace PrivacyPipe.Infrastructure.Persistence;

public static class DatabaseMigration
{
    public static async Task ApplyAsync(PrivacyPipeDbContext context, CancellationToken cancellationToken = default)
    {
        // Fail before migrating if the explicitly provisioned database is unavailable.
        try
        {
            await context.Database.OpenConnectionAsync(cancellationToken);
        }
        catch (NpgsqlException)
        {
            throw new InvalidOperationException(
                "Could not connect to the PostgreSQL database. Check that it is running and the application credentials are correct.");
        }
        catch (TimeoutException)
        {
            throw new InvalidOperationException("Timed out connecting to the PostgreSQL database.");
        }

        try
        {
            await context.Database.MigrateAsync(cancellationToken);
        }
        catch (NpgsqlException error)
        {
            // Do not propagate server error detail or a connection string across the application boundary.
            string category = error is PostgresException postgres ? postgres.SqlState : "connection";
            throw new InvalidOperationException($"PostgreSQL migration failed ({category}).");
        }
        finally
        {
            await context.Database.CloseConnectionAsync();
        }
    }
}
