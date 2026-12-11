using System.Text.Json;
using System.Text.Json.Serialization;
using PrivacyPipe.Application.Browser;
using PrivacyPipe.BrowserWorker;

// One explicitly supplied fictional task; this process has no database, provider or operator secret.
if (args is not ["--fixture-preview"]) return 2;
using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
try
{
    char[] input = new char[2049];
    int length = await Console.In.ReadBlockAsync(input.AsMemory(), timeout.Token);
    if (length is 0 or > 2048) return 2;
    var task = JsonSerializer.Deserialize<BrowserFixtureTask>(input.AsSpan(0, length), new JsonSerializerOptions
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    });
    if (task is null) return 2;
    var outcome = await new FixtureBrowserRunner(TimeProvider.System).PreviewAsync(task, timeout.Token);
    Console.WriteLine(JsonSerializer.Serialize(outcome));
    return 0;
}
catch (Exception error) when (error is JsonException or ArgumentException or OperationCanceledException or IOException)
{
    // Deliberately no input, URL or exception strings.
    return 2;
}
