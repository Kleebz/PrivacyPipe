using Microsoft.VisualStudio.TestTools.UnitTesting;
using PrivacyPipe.Application.Agents;
using PrivacyPipe.Domain.Cases;
using PrivacyPipe.Infrastructure.Agents.Codex;

namespace PrivacyPipe.Infrastructure.Tests;

[TestClass]
public sealed class CodexFixtureProviderTests
{
    private static readonly AgentInput Facts = new(AgentAnalysisKind.MatchReview, AttemptStatus.AwaitingAction, 1, 2);
    private static readonly CodexFixtureConfiguration OptIn = new(true, true, CodexAuthenticationMode.ChatGptSubscription);
    private const string ValidEvents = """
        {"type":"thread.started","thread_id":"fictional"}
        {"type":"turn.started"}
        {"type":"item.completed","item":{"type":"agent_message","text":"{\"recommendation\":2,\"reason\":1}"}}
        {"type":"turn.completed","usage":{"input_tokens":100,"cached_input_tokens":20,"output_tokens":10,"reasoning_output_tokens":2}}
        """;

    [TestMethod]
    public async Task MockTransportReceivesOnlyFixedPlanAndRedactedFactsAfterOptIn()
    {
        var transport = new MockTransport((_, _) => Task.FromResult(new CodexFixtureReply(CodexTransportStatus.Completed, ValidEvents)));
        var disabled = new CodexFixtureProvider(new(), transport);
        Assert.AreEqual(AgentProviderStatus.Unavailable, (await disabled.AnalyzeAsync(Facts, CancellationToken.None)).Status);
        Assert.AreEqual(0, transport.Calls);
        var noOptIn = new CodexFixtureProvider(new(true, false, CodexAuthenticationMode.ApiKey), transport);
        Assert.AreEqual(AgentProviderStatus.Unavailable, (await noOptIn.AnalyzeAsync(Facts, CancellationToken.None)).Status);
        Assert.AreEqual(0, transport.Calls);

        var provider = new CodexFixtureProvider(OptIn, transport);
        var reply = await provider.AnalyzeAsync(Facts, CancellationToken.None);
        Assert.AreEqual(AgentAnalysisStatus.Advisory, AgentOutputValidation.Parse(Facts.Kind, reply, 1024).Status);
        Assert.AreEqual(new AgentTokenUsage(100, 20, 10, 2), reply.Usage);
        Assert.AreEqual(1, transport.Calls);
        var plan = transport.Last!;
        Assert.AreEqual(CodexAuthenticationMode.ChatGptSubscription, plan.Authentication);
        Assert.Contains("read-only", plan.Arguments);
        Assert.Contains("--ignore-user-config", plan.Arguments);
        Assert.Contains("features.shell_tool=false", plan.Arguments);
        Assert.Contains("web_search=\"disabled\"", plan.Arguments);
        Assert.Contains("approval_policy=\"never\"", plan.Arguments);
        Assert.Contains("\"additionalProperties\":false", plan.OutputSchema);
        Assert.DoesNotContain("ProfileId", plan.Prompt);
        Assert.DoesNotContain("OwnerId", plan.Prompt);
        Assert.DoesNotContain("AttemptId", plan.Prompt);
        Assert.DoesNotContain("fixture@example.invalid", plan.Prompt);
        Assert.DoesNotContain(ValidEvents, reply.ToString());
    }

    [TestMethod]
    [DataRow(CodexTransportStatus.Unavailable, AgentAnalysisStatus.Unavailable)]
    [DataRow(CodexTransportStatus.QuotaExceeded, AgentAnalysisStatus.ProviderQuota)]
    [DataRow(CodexTransportStatus.Denied, AgentAnalysisStatus.InvalidOutput)]
    public async Task FailureAndQuotaAreTyped(CodexTransportStatus transportStatus, AgentAnalysisStatus expected)
    {
        var provider = new CodexFixtureProvider(OptIn, new MockTransport((_, _) => Task.FromResult(new CodexFixtureReply(transportStatus))));
        Assert.AreEqual(expected, AgentOutputValidation.Parse(Facts.Kind, await provider.AnalyzeAsync(Facts, CancellationToken.None), 1024).Status);
    }

    [TestMethod]
    public async Task MockToolActivityMalformedEventsAndBadUsageAreRejected()
    {
        var cases = new[]
        {
            ValidEvents.Replace("\"type\":\"agent_message\"", "\"type\":\"command_execution\""),
            ValidEvents.Replace("\"type\":\"agent_message\"", "\"type\":\"mcp_tool_call\""),
            ValidEvents.Replace("\"input_tokens\":100", "\"input_tokens\":-1"),
            ValidEvents.Replace("\"type\":\"turn.completed\"", "\"type\":\"unknown\""),
            new string('x', 16385),
            "invalid jsonl",
        };
        foreach (string events in cases)
        {
            var provider = new CodexFixtureProvider(OptIn, new MockTransport((_, _) =>
                Task.FromResult(new CodexFixtureReply(CodexTransportStatus.Completed, events))));
            var result = await provider.AnalyzeAsync(Facts, CancellationToken.None);
            Assert.AreEqual(AgentAnalysisStatus.InvalidOutput, AgentOutputValidation.Parse(Facts.Kind, result, 1024).Status);
        }
    }

    [TestMethod]
    public async Task CancellationReachesMockTransport()
    {
        using var cancel = new CancellationTokenSource();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var transport = new MockTransport(async (_, ct) =>
        {
            entered.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, ct);
            return new(CodexTransportStatus.Completed);
        });
        var provider = new CodexFixtureProvider(OptIn, transport);
        var running = provider.AnalyzeAsync(Facts, cancel.Token);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await cancel.CancelAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() => running);
    }

    private sealed class MockTransport(Func<CodexFixtureCommand, CancellationToken, Task<CodexFixtureReply>> run)
        : ICodexFixtureCommandTransport
    {
        public int Calls { get; private set; }
        public CodexFixtureCommand? Last { get; private set; }
        public Task<CodexFixtureReply> RunMockAsync(CodexFixtureCommand command, CancellationToken ct)
        {
            Calls++;
            Last = command;
            return run(command, ct);
        }
    }
}
