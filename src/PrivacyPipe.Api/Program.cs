using PrivacyPipe.Api;
using PrivacyPipe.Api.Auth;
using PrivacyPipe.Infrastructure.Persistence;
using PrivacyPipe.Infrastructure.Protection;

try
{
    if (args is ["--migrate"])
    {
        var configuration = new ConfigurationBuilder().AddEnvironmentVariables().Build();
        ApiHost.ValidateDryRun(configuration);
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        await using var database = new PrivacyPipeDbContext(ApiHost.ReadDatabase(configuration));
        await DatabaseMigration.ApplyAsync(database, timeout.Token);
        Console.WriteLine("PrivacyPipe database migrations applied.");
    }
    else
    {
        if (args.Length != 0) throw new ApiConfigurationException("Unsupported API argument.");
        var app = await ApiHost.BuildAsync(WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = Environments.Production,
        }));
        await app.RunAsync();
    }
}
catch (Exception error) when (error is ApiConfigurationException or ProtectedStorageException)
{
    Console.Error.WriteLine(error.Message);
    Environment.ExitCode = 1;
}
catch (Exception)
{
    Console.Error.WriteLine("PrivacyPipe API startup or shutdown failed.");
    Environment.ExitCode = 1;
}
