using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PrivacyPipe.Application.Retention;
using PrivacyPipe.Infrastructure.Persistence;
using PrivacyPipe.Infrastructure.Profiles;
using PrivacyPipe.Infrastructure.Retention;

namespace PrivacyPipe.Infrastructure.Recovery;

/// <summary>Explicit private independent manifest store; never silently overwrites a newer marker set.</summary>
public sealed class ProtectedDeletionManifestFile
{
    private readonly string directory;
    private readonly string keyPath;
    private string ManifestPath => Path.Combine(directory, "deletion-markers.ppb");

    public ProtectedDeletionManifestFile(string directory, string keyPath)
    {
        if (OperatingSystem.IsWindows() || !Path.IsPathFullyQualified(directory) || !Path.IsPathFullyQualified(keyPath))
            throw new InvalidOperationException("Private recovery location required.");
        this.directory = Path.GetFullPath(directory);
        this.keyPath = Path.GetFullPath(keyPath);
        RequirePrivateDirectory(new DirectoryInfo(this.directory));
        var key = new FileInfo(this.keyPath);
        RequirePrivateDirectory(key.Directory!);
        RequirePrivateFile(key);
        if (key.Length != 32) throw new InvalidOperationException("Invalid manifest key.");
    }

    public async Task<DeletionManifest> ReadAsync(CancellationToken ct)
    {
        var file = new FileInfo(ManifestPath);
        if (!file.Exists) return new([]);
        RequirePrivateFile(file);
        if (file.Length > BackupEnvelope.MaximumBytes + 64) throw new InvalidOperationException("Manifest exceeds bound.");
        byte[] key = await ReadKeyAsync(ct);
        try
        {
            byte[] bytes = BackupEnvelope.Open(await File.ReadAllBytesAsync(file.FullName, ct), key,
                BackupPurpose.DeletionManifest, DateTimeOffset.UtcNow);
            try { return JsonSerializer.Deserialize<DeletionManifest>(bytes) ?? throw new InvalidOperationException("Invalid manifest."); }
            finally { CryptographicOperations.ZeroMemory(bytes); }
        }
        finally { CryptographicOperations.ZeroMemory(key); }
    }

    public async Task MergeAsync(DeletionManifest supplied, CancellationToken ct)
    {
        if (OperatingSystem.IsWindows()) throw new PlatformNotSupportedException("Unix manifest protection required.");
        RequirePrivateDirectory(new DirectoryInfo(directory));
        var existing = await ReadAsync(ct);
        var merged = existing.Markers.Concat(supplied.Markers).GroupBy(m => m.Key, StringComparer.Ordinal)
            .Select(group =>
            {
                if (group.Select(m => m.Kind).Distinct().Count() != 1) throw new InvalidOperationException("Conflicting deletion marker.");
                return group.OrderBy(m => m.PurgedAt).First();
            }).OrderBy(m => m.Key, StringComparer.Ordinal).ToArray();
        if (merged.Length > 100000) throw new InvalidOperationException("Manifest exceeds bound.");
        var data = JsonSerializer.SerializeToUtf8Bytes(new DeletionManifest(merged));
        byte[] key = await ReadKeyAsync(ct);
        string temporary = Path.Combine(directory, $".manifest-{Guid.NewGuid():N}.tmp");
        try
        {
            var encrypted = BackupEnvelope.Seal(data, key, BackupPurpose.DeletionManifest, DateTimeOffset.UtcNow, new());
            await using (var output = new FileStream(temporary, new FileStreamOptions
            {
                Mode = FileMode.CreateNew,
                Access = FileAccess.Write,
                Share = FileShare.None,
                UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite
            }))
            {
                await output.WriteAsync(encrypted, ct);
                await output.FlushAsync(ct);
                output.Flush(flushToDisk: true);
            }
            // Same-directory atomic replacement, only after authenticated union and file flush.
            File.Move(temporary, ManifestPath, overwrite: true);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(data);
            CryptographicOperations.ZeroMemory(key);
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }

    public async Task VerifySynchronizedAsync(PrivacyPipeDbContext db, CancellationToken ct)
    {
        var manifest = await ReadAsync(ct);
        var stored = await db.Set<DeletionMarkerRow>().AsNoTracking().Select(row => new { row.Key, row.Kind }).ToListAsync(ct);
        var independent = manifest.Markers.Select(row => (row.Key, row.Kind)).ToHashSet();
        if (!independent.SetEquals(stored.Select(row => (row.Key, row.Kind))))
            throw new InvalidOperationException("Independent deletion manifest requires reconciliation before API startup.");
        var profiles = await db.Set<ProfileRow>().AsNoTracking().Select(row => new { row.Id, row.OwnerId }).ToListAsync(ct);
        if (profiles.Any(row => independent.Contains((DeletionMarkers.Profile(row.OwnerId, row.Id), DeletionMarkerKind.Profile))))
            throw new InvalidOperationException("Restored profile requires reconciliation before API startup.");
    }

    private async Task<byte[]> ReadKeyAsync(CancellationToken ct)
    {
        var file = new FileInfo(keyPath);
        RequirePrivateFile(file);
        if (file.Length != 32) throw new InvalidOperationException("Invalid manifest key.");
        return await File.ReadAllBytesAsync(keyPath, ct);
    }

    private static void RequirePrivateDirectory(DirectoryInfo info)
    {
        if (OperatingSystem.IsWindows() || !info.Exists || info.LinkTarget is not null || HasExternalAccess(File.GetUnixFileMode(info.FullName)))
            throw new InvalidOperationException("Recovery directory must be private.");
    }
    private static void RequirePrivateFile(FileInfo file)
    {
        if (OperatingSystem.IsWindows() || !file.Exists || file.LinkTarget is not null || HasExternalAccess(File.GetUnixFileMode(file.FullName)))
            throw new InvalidOperationException("Recovery file must be private.");
    }
    private static bool HasExternalAccess(UnixFileMode mode) => (mode & (UnixFileMode.GroupRead | UnixFileMode.GroupWrite |
        UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherWrite | UnixFileMode.OtherExecute)) != 0;
}
