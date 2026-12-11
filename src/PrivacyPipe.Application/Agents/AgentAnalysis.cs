using System.Text.Json;
using PrivacyPipe.Domain.Cases;
using PrivacyPipe.Domain.Profiles;

namespace PrivacyPipe.Application.Agents;

[Flags]
public enum AgentAnalysisKind { MatchReview = 1, ResponseReview = 2, ProcedureReview = 4 }
public enum AgentRecommendation { HumanReview = 1, InsufficientEvidence, CheckReviewedProcedure }
public enum AgentReason { AmbiguousFacts = 1, IncompleteFacts, ProcedureUncertain }
public enum AgentProviderStatus { Responded = 1, Unavailable, QuotaExceeded }
public enum AgentAnalysisStatus { Disabled = 1, Denied, Reserved, BudgetExhausted, Advisory, InvalidOutput, Unavailable, TimedOut, Cancelled, ProviderQuota }

public sealed record AgentInput(AgentAnalysisKind Kind, AttemptStatus AttemptState, int HighFindings, int AmbiguousFindings);
public sealed record AgentProposal(AgentRecommendation Recommendation, AgentReason Reason);
public sealed record AgentTokenUsage(int Input, int CachedInput, int Output, int ReasoningOutput)
{
    public bool IsValid => Input is >= 0 and <= 100000000 && Output is >= 0 and <= 100000000 &&
        CachedInput >= 0 && CachedInput <= Input && ReasoningOutput >= 0 && ReasoningOutput <= Output;
}
public sealed record AgentAnalysisResult(AgentAnalysisStatus Status, AgentProposal? Proposal = null, AgentTokenUsage? Usage = null);
public sealed record AgentReservation(AgentAnalysisResult Result, AgentInput? Input = null);

/// <summary>Only typed sanitized facts are sent to an optional analysis provider; no tools or authority.</summary>
public interface IAgentAnalysisProvider
{
    AgentAnalysisKind Capabilities { get; }
    Task<AgentProviderReply> AnalyzeAsync(AgentInput input, CancellationToken ct);
}

public sealed class AgentProviderReply(AgentProviderStatus status, string? json = null, AgentTokenUsage? usage = null)
{
    public AgentProviderStatus Status { get; } = status;
    [System.Text.Json.Serialization.JsonIgnore]
    public string? Json { get; } = json;
    public AgentTokenUsage? Usage { get; } = usage;
    public override string ToString() => "AgentProviderReply [redacted]";
}

public sealed record AgentLimits
{
    public AgentLimits(int perProfileDaily = 3, int globalDaily = 10, int callSeconds = 5, int maximumOutputChars = 1024)
    {
        if (perProfileDaily < 1 || globalDaily < perProfileDaily || globalDaily > 1000 ||
            callSeconds is < 1 or > 30 || maximumOutputChars is < 80 or > 2048)
            throw new ArgumentException("Invalid bounded analysis limits.");
        PerProfileDaily = perProfileDaily;
        GlobalDaily = globalDaily;
        CallSeconds = callSeconds;
        MaximumOutputChars = maximumOutputChars;
    }
    public int PerProfileDaily { get; }
    public int GlobalDaily { get; }
    public int CallSeconds { get; }
    public int MaximumOutputChars { get; }
}

public interface IAgentAnalysisLedger
{
    Task<AgentReservation> ReserveAsync(OperatorId owner, ProfileId profile, AttemptId attempt, Guid request,
        AgentAnalysisKind kind, AgentLimits limits, CancellationToken ct);
    Task<AgentAnalysisResult> CompleteAsync(OperatorId owner, ProfileId profile, Guid request,
        AgentAnalysisResult result, CancellationToken ct);
}

public static class AgentOutputValidation
{
    public static AgentAnalysisResult Parse(AgentAnalysisKind kind, AgentProviderReply reply, int maximumOutputChars)
    {
        if (reply.Status == AgentProviderStatus.Unavailable) return new(AgentAnalysisStatus.Unavailable);
        if (reply.Status == AgentProviderStatus.QuotaExceeded) return new(AgentAnalysisStatus.ProviderQuota);
        if (reply.Status != AgentProviderStatus.Responded || reply.Json is not { Length: > 0 } json || json.Length > maximumOutputChars)
            return new(AgentAnalysisStatus.InvalidOutput);
        try
        {
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 3 });
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return new(AgentAnalysisStatus.InvalidOutput);
            var properties = root.EnumerateObject().ToArray();
            if (properties.Length != 2 || properties.Count(p => p.Name == "recommendation") != 1 ||
                properties.Count(p => p.Name == "reason") != 1 ||
                !root.GetProperty("recommendation").TryGetInt32(out int recommendation) || !root.GetProperty("reason").TryGetInt32(out int reason))
                return new(AgentAnalysisStatus.InvalidOutput);
            var proposal = new AgentProposal((AgentRecommendation)recommendation, (AgentReason)reason);
            return Valid(kind, proposal) ? new(AgentAnalysisStatus.Advisory, proposal) : new(AgentAnalysisStatus.InvalidOutput);
        }
        catch (Exception error) when (error is JsonException or InvalidOperationException or FormatException)
        {
            return new(AgentAnalysisStatus.InvalidOutput);
        }
    }

    public static bool Valid(AgentAnalysisKind kind, AgentProposal proposal) =>
        Enum.IsDefined(kind) && Enum.IsDefined(proposal.Reason) && proposal.Recommendation switch
        {
            AgentRecommendation.HumanReview => true,
            AgentRecommendation.InsufficientEvidence => kind == AgentAnalysisKind.MatchReview && proposal.Reason != AgentReason.ProcedureUncertain,
            AgentRecommendation.CheckReviewedProcedure => kind == AgentAnalysisKind.ProcedureReview && proposal.Reason == AgentReason.ProcedureUncertain,
            _ => false
        };
}

/// <summary>Optional, bounded, advisory-only analysis. Disabled by default; no side-effect or tool surface.</summary>
public sealed class AgentAnalysisCoordinator(IAgentAnalysisLedger ledger, IAgentAnalysisProvider? provider,
    AgentLimits limits, bool enabled = false)
{
    public async Task<AgentAnalysisResult> AnalyzeAsync(OperatorId owner, ProfileId profile, AttemptId attempt,
        Guid request, AgentAnalysisKind kind, CancellationToken ct)
    {
        if (!enabled || provider is null) return new(AgentAnalysisStatus.Disabled);
        if (!Enum.IsDefined(kind) || (provider.Capabilities & kind) != kind) return new(AgentAnalysisStatus.Denied);
        var reservation = await ledger.ReserveAsync(owner, profile, attempt, request, kind, limits, ct);
        if (reservation.Input is null) return reservation.Result;
        AgentAnalysisResult result;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(limits.CallSeconds));
        try
        {
            var reply = await provider.AnalyzeAsync(reservation.Input, timeout.Token).WaitAsync(timeout.Token);
            result = reply is null ? new(AgentAnalysisStatus.InvalidOutput) : AgentOutputValidation.Parse(kind, reply, limits.MaximumOutputChars);
            if (reply?.Usage is { IsValid: true } usage) result = result with { Usage = usage };
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Reservation remains spent; no replay can invoke the provider again.
            throw;
        }
        catch (OperationCanceledException) { result = new(AgentAnalysisStatus.TimedOut); }
        catch (Exception) { result = new(AgentAnalysisStatus.Unavailable); }
        return await ledger.CompleteAsync(owner, profile, request, result, ct);
    }
}

/// <summary>Deterministic fictional provider; does not perform external I/O.</summary>
public sealed class FixtureAgentProvider : IAgentAnalysisProvider
{
    public AgentAnalysisKind Capabilities => AgentAnalysisKind.MatchReview | AgentAnalysisKind.ResponseReview | AgentAnalysisKind.ProcedureReview;
    public Task<AgentProviderReply> AnalyzeAsync(AgentInput input, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        string response = input.Kind switch
        {
            AgentAnalysisKind.MatchReview => """{"recommendation":2,"reason":1}""",
            AgentAnalysisKind.ProcedureReview => """{"recommendation":3,"reason":3}""",
            _ => """{"recommendation":1,"reason":2}"""
        };
        return Task.FromResult(new AgentProviderReply(AgentProviderStatus.Responded, response));
    }
}
