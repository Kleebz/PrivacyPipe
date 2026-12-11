using System.Security.Cryptography;
using PrivacyPipe.Application.Retention;
using PrivacyPipe.Infrastructure.Recovery;

if (args is not ["seal-database"] and not ["open-database"]) return 2;
using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
byte[]? key = null;
byte[]? input = null;
byte[]? output = null;
try
{
    string path = Environment.GetEnvironmentVariable("PRIVACYPIPE_BACKUP_KEY_FILE") ??
        throw new InvalidOperationException("Backup key required.");
    if (OperatingSystem.IsWindows()) throw new InvalidOperationException("Unix key permissions required.");
    var info = new FileInfo(path);
    if (!info.Exists || info.LinkTarget is not null || info.Length != 32 ||
        (File.GetUnixFileMode(path) & (UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute |
            UnixFileMode.OtherRead | UnixFileMode.OtherWrite | UnixFileMode.OtherExecute)) != 0)
        throw new InvalidOperationException("Invalid private backup key.");
    var directory = info.Directory ?? throw new InvalidOperationException("Invalid key directory.");
    if (directory.LinkTarget is not null || (File.GetUnixFileMode(directory.FullName) &
        (UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute | UnixFileMode.OtherRead |
            UnixFileMode.OtherWrite | UnixFileMode.OtherExecute)) != 0)
        throw new InvalidOperationException("Private key directory required.");
    key = File.ReadAllBytes(path);
    using var inputStream = Console.OpenStandardInput();
    using var buffer = new MemoryStream();
    byte[] chunk = new byte[65536];
    try
    {
        int n;
        while ((n = await inputStream.ReadAsync(chunk, timeout.Token)) > 0)
        {
            if (buffer.Length + n > BackupEnvelope.MaximumBytes + 64)
                throw new InvalidOperationException("Backup exceeds bounded local format.");
            buffer.Write(chunk, 0, n);
        }
        input = buffer.ToArray();
    }
    finally
    {
        CryptographicOperations.ZeroMemory(chunk);
        if (buffer.TryGetBuffer(out var segment)) CryptographicOperations.ZeroMemory(segment.AsSpan());
    }
    int days = 30;
    if (Environment.GetEnvironmentVariable("PRIVACYPIPE_BACKUP_DAYS") is { } raw && !int.TryParse(raw, out days))
        throw new InvalidOperationException("Invalid backup retention.");
    output = args[0] == "seal-database"
        ? BackupEnvelope.Seal(input, key, BackupPurpose.Database, DateTimeOffset.UtcNow, new RetentionSettings(backupDays: days))
        : BackupEnvelope.Open(input, key, BackupPurpose.Database, DateTimeOffset.UtcNow);
    // Never write any unauthenticated plaintext.
    await Console.OpenStandardOutput().WriteAsync(output, timeout.Token);
    return 0;
}
catch (Exception)
{
    Console.Error.WriteLine("PrivacyPipe backup operation failed (no data or credentials logged).");
    return 1;
}
finally
{
    if (key is not null) CryptographicOperations.ZeroMemory(key);
    if (input is not null) CryptographicOperations.ZeroMemory(input);
    if (output is not null) CryptographicOperations.ZeroMemory(output);
}
