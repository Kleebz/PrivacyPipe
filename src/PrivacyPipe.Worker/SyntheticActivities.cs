using Microsoft.EntityFrameworkCore;
using PrivacyPipe.Application.Policy;
using PrivacyPipe.Application.Workflows;
using PrivacyPipe.Domain.Cases;
using PrivacyPipe.Infrastructure.Persistence;
using PrivacyPipe.Infrastructure.Workflows;
using PrivacyPipe.Workflows;
using Temporalio.Activities;
using Temporalio.Exceptions;

namespace PrivacyPipe.Worker;

public sealed class SyntheticActivities(Func<CancellationToken, Task<PrivacyPipeDbContext>> open, TimeProvider clock, PolicyLimits limits)
{
    [Activity(SyntheticAttemptContract.TickActivity)]
    public Task<SyntheticProgress> TickAsync(Guid attemptId) => RunAsync(attemptId, false);

    [Activity(SyntheticAttemptContract.CancelActivity)]
    public Task<SyntheticProgress> CancelAsync(Guid attemptId) => RunAsync(attemptId, true);

    private async Task<SyntheticProgress> RunAsync(Guid attemptId, bool cancel)
    {
        var ct = ActivityExecutionContext.Current.CancellationToken;
        try
        {
            await using var context = await open(ct);
            var store = new SyntheticAttemptStore(context, clock, limits);
            return cancel ? await store.CancelAsync(new AttemptId(attemptId), ct) : await store.TickAsync(new AttemptId(attemptId), ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            // Do not include raw provider/SQL exception text or payloads in workflow history.
            throw new ApplicationFailureException("Synthetic local activity failed.", "SyntheticActivityFailure");
        }
    }

    // Explicit test-only integration host. No runtime database configuration or decryption keys.
    public static SyntheticActivities ForIsolatedTests()
    {
        if (Environment.GetEnvironmentVariable("PRIVACYPIPE_TEMPORAL_TEST") != "1" ||
            Environment.GetEnvironmentVariable("PRIVACYPIPE_TEMPORAL_NAMESPACE") != "privacypipe-test" ||
            !int.TryParse(Environment.GetEnvironmentVariable("PRIVACYPIPE_INTEGRATION_PORT"), out int port) ||
            Environment.GetEnvironmentVariable("PRIVACYPIPE_INTEGRATION_PASSWORD_FILE") is not { } passwordFile)
            throw new InvalidOperationException("Synthetic test worker requires isolated database configuration.");

        async Task<PrivacyPipeDbContext> OpenAsync(CancellationToken ct)
        {
            string password = (await File.ReadAllTextAsync(passwordFile, ct)).TrimEnd('\r', '\n');
            var context = new PrivacyPipeDbContext(LocalDatabase.CreateOptions(port, password, "privacypipe_test", "privacypipe_test_app"));
            try
            {
                await context.Database.OpenConnectionAsync(ct);
                await using var command = context.Database.GetDbConnection().CreateCommand();
                command.CommandText = "SELECT current_database(), current_user";
                await using var reader = await command.ExecuteReaderAsync(ct);
                if (!await reader.ReadAsync(ct) || reader.GetString(0) != "privacypipe_test" || reader.GetString(1) != "privacypipe_test_app")
                    throw new InvalidOperationException("Unexpected synthetic test database.");
                return context;
            }
            catch
            {
                await context.DisposeAsync();
                throw;
            }
        }
        return new(OpenAsync, TimeProvider.System, new());
    }
}
