using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace PrivacyPipe.Cli;

public sealed record ClientResult(int ExitCode, JsonElement Output);

/// <summary>Bounded loopback-only client; no arbitrary network destinations or credential arguments.</summary>
public sealed class LocalApiClient : IDisposable
{
    private readonly HttpClient http;
    private const int MaximumResponse = 256 * 1024;

    public LocalApiClient(int port, string tokenFile)
    {
        if (port is < 1 or > 65535 || OperatingSystem.IsWindows())
            throw new ArgumentException("Private Unix credential and local port required.");
        var file = new FileInfo(tokenFile);
        RequirePrivate(file.FullName);
        RequirePrivate(file.DirectoryName!);
        using var stream = file.OpenRead();
        if (stream.Length is < 64 or > 66) throw new ArgumentException("Invalid credential.");
        using var reader = new StreamReader(stream);
        var token = reader.ReadToEnd().TrimEnd('\r', '\n');
        if (token.Length != 64 || !token.All(char.IsAsciiHexDigit)) throw new ArgumentException("Invalid credential.");
        http = new HttpClient(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false, UseCookies = false })
        {
            BaseAddress = new Uri($"http://127.0.0.1:{port}/"),
            Timeout = Timeout.InfiniteTimeSpan
        };
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }

    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    private static void RequirePrivate(string path)
    {
        const UnixFileMode others = UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute |
            UnixFileMode.OtherRead | UnixFileMode.OtherWrite | UnixFileMode.OtherExecute;
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0 || (File.GetUnixFileMode(path) & others) != 0)
            throw new ArgumentException("Invalid private credential location.");
    }

    public Task<ClientResult> McpStatusAsync(CancellationToken ct) => SendAsync("/api/mcp/status", null, ct);
    public Task<ClientResult> McpHistoryAsync(Guid id, CancellationToken ct) => SendAsync($"/api/mcp/cases/{id:D}", null, ct);
    public Task<ClientResult> McpPendingAsync(CancellationToken ct) => SendAsync("/api/mcp/pending", null, ct);
    public Task<ClientResult> StatusAsync(CancellationToken ct) => SendAsync("/api/ops", null, ct);
    public Task<ClientResult> OverviewAsync(CancellationToken ct) => SendAsync("/api/dashboard", null, ct);
    public Task<ClientResult> HistoryAsync(Guid id, CancellationToken ct) => SendAsync($"/api/dashboard/cases/{id:D}", null, ct);
    public Task<ClientResult> PendingAsync(CancellationToken ct) => SendAsync("/api/pending-actions?limit=100", null, ct);
    public Task<ClientResult> PauseAsync(bool paused, CancellationToken ct) => SendAsync("/api/ops/pause", new { paused }, ct);
    public Task<ClientResult> DiscoverAsync(Guid profile, string site, Guid requestId, CancellationToken ct) =>
        SendAsync("/api/discovery/fixture", new { profileId = profile, site, requestId, confirmed = true }, ct);

    private async Task<ClientResult> SendAsync(string path, object? body, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        try
        {
            using var request = new HttpRequestMessage(body is null ? HttpMethod.Get : HttpMethod.Post, path);
            if (body is not null) request.Content = JsonContent.Create(body);
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            if (!response.IsSuccessStatusCode) return response.StatusCode switch
            {
                HttpStatusCode.BadRequest => Error(2, "invalid_request"),
                HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => Error(3, "access_denied"),
                HttpStatusCode.NotFound => Error(4, "not_found"),
                HttpStatusCode.Conflict => Error(5, "conflict"),
                _ => Error(6, "unavailable")
            };
            if (response.StatusCode == HttpStatusCode.NoContent)
                return new(0, JsonSerializer.SerializeToElement(new { ok = true }));
            if (response.Content.Headers.ContentLength > MaximumResponse) return Error(6, "response_limit");
            using var source = await response.Content.ReadAsStreamAsync(timeout.Token);
            using var buffer = new MemoryStream();
            byte[] chunk = new byte[8192];
            int read;
            while ((read = await source.ReadAsync(chunk, timeout.Token)) != 0)
            {
                if (buffer.Length + read > MaximumResponse) return Error(6, "response_limit");
                buffer.Write(chunk, 0, read);
            }
            using var json = JsonDocument.Parse(buffer.ToArray());
            return new(0, json.RootElement.Clone());
        }
        catch (Exception error) when (error is HttpRequestException or IOException or JsonException or OperationCanceledException)
        {
            return Error(6, "unavailable");
        }
    }

    public static ClientResult Error(int code, string category) => new(code, JsonSerializer.SerializeToElement(new { error = category }));
    public void Dispose() => http.Dispose();
}
