using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Server;
using PrivacyPipe.Cli;
using PrivacyPipe.Mcp;

try
{
    string? rawPort = Environment.GetEnvironmentVariable("PRIVACYPIPE_API_PORT");
    int port = rawPort is null ? 5080 : int.Parse(rawPort, System.Globalization.CultureInfo.InvariantCulture);
    using var client = new LocalApiClient(port, Environment.GetEnvironmentVariable("PRIVACYPIPE_MCP_TOKEN_FILE") ?? "");
    var builder = Host.CreateApplicationBuilder([]);
    builder.Logging.ClearProviders(); // stdout is exclusively MCP protocol; never log tool input.
    builder.Services.AddSingleton(client);
    builder.Services.AddMcpServer().WithStdioServerTransport().WithTools<ReadTools>();
    await builder.Build().RunAsync();
    return 0;
}
catch (Exception error) when (error is ArgumentException or IOException or UnauthorizedAccessException or FormatException or OverflowException)
{
    Console.Error.WriteLine("Invalid private MCP configuration.");
    return 2;
}
