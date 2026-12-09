using Microsoft.EntityFrameworkCore.Design;

namespace PrivacyPipe.Infrastructure.Persistence;

public sealed class DesignTimeDatabaseFactory : IDesignTimeDbContextFactory<PrivacyPipeDbContext>
{
    public PrivacyPipeDbContext CreateDbContext(string[] args)
    {
        var file = Environment.GetEnvironmentVariable("PRIVACYPIPE_DB_APP_PASSWORD_FILE");
        if (string.IsNullOrWhiteSpace(file) || !File.Exists(file))
        {
            throw new InvalidOperationException("Set PRIVACYPIPE_DB_APP_PASSWORD_FILE to a protected application password file.");
        }

        var password = File.ReadAllText(file).TrimEnd('\r', '\n');
        var portSetting = Environment.GetEnvironmentVariable("PRIVACYPIPE_DB_PORT") ?? "5432";
        if (!int.TryParse(portSetting, out int port))
        {
            throw new InvalidOperationException("PRIVACYPIPE_DB_PORT must be a numeric local port.");
        }

        return new PrivacyPipeDbContext(LocalDatabase.CreateOptions(port, password));
    }
}
