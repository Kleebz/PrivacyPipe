using PrivacyPipe.Domain.Brokers;
using PrivacyPipe.Domain.Cases;
using PrivacyPipe.Domain.Profiles;

namespace PrivacyPipe.Application.Browser;

public enum BrowserFixtureScenario { FormPreview = 1, Challenge, UnexpectedNavigation, Unavailable }
public enum BrowserFixtureOutcome { PreviewPrepared = 1, ChallengeDetected, NavigationDenied, RetryableFailure }
public enum BrowserTaskState { Queued = 1, Running, Retryable, PreviewPrepared, ReviewRequired, AlternativeOffered, NavigationDenied, Expired }

public sealed record BrowserFixtureTask(Guid Id, BrowserFixtureScenario Scenario, Guid SessionReference, DateTimeOffset ExpiresAt);

public sealed record BrowserTaskView(Guid Id, ProfileId Profile, AttemptId Attempt, BrowserTaskState State,
    Guid SessionReference, DateTimeOffset ExpiresAt, BrokerChannelKind? ReviewedAlternative);

/// <summary>Unlogged one-task credential. The browser runner never receives identity or provider secrets.</summary>
public sealed class BrowserTaskCredential(Guid taskId, string secret)
{
    public Guid TaskId { get; } = taskId;
    [System.Text.Json.Serialization.JsonIgnore]
    public string Secret { get; } = secret;
    public override string ToString() => "BrowserTaskCredential [redacted]";
}
