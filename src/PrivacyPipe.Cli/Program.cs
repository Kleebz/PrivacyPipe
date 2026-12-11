using PrivacyPipe.Cli;

ClientResult result;
try
{
    string? configuredPort = Environment.GetEnvironmentVariable("PRIVACYPIPE_API_PORT");
    int port = configuredPort is null ? 5080 : int.Parse(configuredPort, System.Globalization.CultureInfo.InvariantCulture);
    using var client = new LocalApiClient(port, Environment.GetEnvironmentVariable("PRIVACYPIPE_CLI_TOKEN_FILE") ?? "");
    result = await CliCommands.RunAsync(client, args, CancellationToken.None);
}
catch (Exception error) when (error is ArgumentException or IOException or UnauthorizedAccessException or FormatException or OverflowException)
{
    result = LocalApiClient.Error(2, "invalid_configuration");
}

Console.WriteLine(result.Output.GetRawText());
return result.ExitCode;
