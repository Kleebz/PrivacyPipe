using PrivacyPipe.Application.Agents;

namespace PrivacyPipe.Infrastructure.Agents;

internal sealed class AgentUsageRow
{
    public Guid Id { get; init; }
    public Guid OwnerId { get; init; }
    public Guid ProfileId { get; init; }
    public Guid ProfileVersion { get; init; }
    public Guid AttemptId { get; init; }
    public AgentAnalysisKind Kind { get; init; }
    public DateTimeOffset RequestedAt { get; init; }
    public bool Reserved { get; init; }
    public AgentAnalysisStatus Status { get; set; }
    public AgentRecommendation? Recommendation { get; set; }
    public AgentReason? Reason { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public int? InputTokens { get; set; }
    public int? CachedInputTokens { get; set; }
    public int? OutputTokens { get; set; }
    public int? ReasoningOutputTokens { get; set; }

    public AgentAnalysisResult Result() => new(Status, Recommendation is { } recommendation && Reason is { } reason
        ? new(recommendation, reason) : null,
        InputTokens is { } input && CachedInputTokens is { } cached && OutputTokens is { } output && ReasoningOutputTokens is { } reasoning
            ? new(input, cached, output, reasoning) : null);
}
