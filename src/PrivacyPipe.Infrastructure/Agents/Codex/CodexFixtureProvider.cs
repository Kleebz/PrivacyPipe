using System.Text.Json;
using PrivacyPipe.Application.Agents;

namespace PrivacyPipe.Infrastructure.Agents.Codex;

public enum CodexAuthenticationMode { Unconfigured, ChatGptSubscription, ApiKey }
public enum CodexTransportStatus { Completed = 1, Unavailable, QuotaExceeded, Denied }
public sealed record CodexFixtureConfiguration(bool Enabled = false, bool OperatorOptIn = false,
    CodexAuthenticationMode Authentication = CodexAuthenticationMode.Unconfigured);

/// <summary>Mock command plan only. There is deliberately no Process, shell, token, filesystem or network transport.</summary>
public sealed record CodexFixtureCommand(CodexAuthenticationMode Authentication, IReadOnlyList<string> Arguments,
    string Prompt, string OutputSchema);
public sealed class CodexFixtureReply(CodexTransportStatus status, string? events = null)
{
    public CodexTransportStatus Status { get; } = status;
    [System.Text.Json.Serialization.JsonIgnore]
    public string? Events { get; } = events;
    public override string ToString() => "CodexFixtureReply [redacted]";
}

public interface ICodexFixtureCommandTransport
{
    Task<CodexFixtureReply> RunMockAsync(CodexFixtureCommand command, CancellationToken ct);
}

/// <summary>First provider's protocol adapter, executable only against injected local mock commands. Live transport remains unavailable.</summary>
public sealed class CodexFixtureProvider(CodexFixtureConfiguration settings, ICodexFixtureCommandTransport transport)
    : IAgentAnalysisProvider
{
    private const string Schema = """
        {"type":"object","properties":{"recommendation":{"type":"integer","enum":[1,2,3]},"reason":{"type":"integer","enum":[1,2,3]}},"required":["recommendation","reason"],"additionalProperties":false}
        """;

    public AgentAnalysisKind Capabilities => AgentAnalysisKind.MatchReview | AgentAnalysisKind.ResponseReview | AgentAnalysisKind.ProcedureReview;

    public async Task<AgentProviderReply> AnalyzeAsync(AgentInput input, CancellationToken ct)
    {
        if (!settings.Enabled || !settings.OperatorOptIn || settings.Authentication is not
            (CodexAuthenticationMode.ChatGptSubscription or CodexAuthenticationMode.ApiKey))
            return new(AgentProviderStatus.Unavailable);
        if (!Enum.IsDefined(input.Kind) || !Enum.IsDefined(input.AttemptState) ||
            input.HighFindings is < 0 or > 1000 || input.AmbiguousFindings is < 0 or > 1000)
            return new(AgentProviderStatus.Responded);
        ct.ThrowIfCancellationRequested();

        // Numbers only: no IDs, user strings, attachment or environment in the prompt.
        string prompt = "Fictional advisory task. Do not use tools or perform actions. Return only the required numeric recommendation and reason. " +
            "Recommendation: 1 human review, 2 insufficient evidence (match review only), 3 check reviewed procedure (procedure review only). " +
            "Reason: 1 ambiguous facts, 2 incomplete facts, 3 procedure uncertain. Facts: " + JsonSerializer.Serialize(input);
        // Documented fixed flags for future isolated transport assessment; never executed by this adapter.
        var command = new CodexFixtureCommand(settings.Authentication, Array.AsReadOnly(new[]
        {
            "exec", "--json", "--ephemeral", "--ignore-user-config", "--sandbox", "read-only",
            "--config", "approval_policy=\"never\"", "--config", "features.shell_tool=false",
            "--config", "web_search=\"disabled\"", "--output-schema", "schema.json", "-"
        }), prompt, Schema);

        var reply = await transport.RunMockAsync(command, ct).WaitAsync(ct);
        if (reply is null || reply.Status == CodexTransportStatus.Unavailable) return new(AgentProviderStatus.Unavailable);
        if (reply.Status == CodexTransportStatus.QuotaExceeded) return new(AgentProviderStatus.QuotaExceeded);
        if (reply.Status != CodexTransportStatus.Completed) return new(AgentProviderStatus.Responded);
        return ParseEvents(reply.Events);
    }

    private static AgentProviderReply ParseEvents(string? events)
    {
        if (events is not { Length: > 0 and <= 16384 }) return new(AgentProviderStatus.Responded);
        try
        {
            string? output = null;
            AgentTokenUsage? usage = null;
            bool started = false, completed = false;
            var lines = events.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (lines.Length > 32) return new(AgentProviderStatus.Responded);
            foreach (var line in lines)
            {
                if (line.Length > 4096 || completed) return new(AgentProviderStatus.Responded);
                using var doc = JsonDocument.Parse(line, new JsonDocumentOptions { MaxDepth = 8 });
                var root = doc.RootElement;
                switch (root.GetProperty("type").GetString())
                {
                    case "thread.started" when !started: break;
                    case "turn.started" when !started: started = true; break;
                    case "item.started" or "item.updated" or "item.completed" when started:
                        var item = root.GetProperty("item");
                        string? type = item.GetProperty("type").GetString();
                        // Even mock tool activity fails closed. For real activation, prevent tool calls before dispatch.
                        if (type is not ("agent_message" or "reasoning")) return new(AgentProviderStatus.Responded);
                        if (type == "agent_message" && root.GetProperty("type").GetString() == "item.completed")
                        {
                            if (output is not null) return new(AgentProviderStatus.Responded);
                            output = item.GetProperty("text").GetString();
                        }
                        break;
                    case "turn.completed" when started:
                        completed = true;
                        if (root.TryGetProperty("usage", out var reported))
                        {
                            usage = new(reported.GetProperty("input_tokens").GetInt32(), reported.GetProperty("cached_input_tokens").GetInt32(),
                                reported.GetProperty("output_tokens").GetInt32(),
                                reported.TryGetProperty("reasoning_output_tokens", out var reasoning) ? reasoning.GetInt32() : 0);
                            if (!usage.IsValid) return new(AgentProviderStatus.Responded);
                        }
                        break;
                    case "turn.failed" or "error": return new(AgentProviderStatus.Unavailable);
                    default: return new(AgentProviderStatus.Responded);
                }
            }
            return completed && output is { Length: > 0 and <= 2048 }
                ? new(AgentProviderStatus.Responded, output, usage) : new(AgentProviderStatus.Responded, usage: usage);
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            return new(AgentProviderStatus.Responded);
        }
    }
}
