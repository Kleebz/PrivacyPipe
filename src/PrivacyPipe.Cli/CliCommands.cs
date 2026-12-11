namespace PrivacyPipe.Cli;

public static class CliCommands
{
    public static Task<ClientResult> RunAsync(LocalApiClient client, string[] args, CancellationToken ct) => args switch
    {
        ["status"] => client.StatusAsync(ct),
        ["overview"] => client.OverviewAsync(ct),
        ["pending"] => client.PendingAsync(ct),
        ["case", var id] when ParseId(id, out Guid caseId) => client.HistoryAsync(caseId, ct),
        ["pause"] => client.PauseAsync(true, ct),
        ["resume", "--confirm"] => client.PauseAsync(false, ct),
        ["discovery", var profile, var site, var request, "--confirm-fixture"]
            when ParseId(profile, out Guid profileId) && ParseId(request, out Guid requestId) &&
                site.Length is > 0 and <= 80 && site.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '-') =>
            client.DiscoverAsync(profileId, site, requestId, ct),
        _ => Task.FromResult(LocalApiClient.Error(2, "invalid_command"))
    };

    private static bool ParseId(string value, out Guid id) => Guid.TryParseExact(value, "D", out id) && id != Guid.Empty;
}
