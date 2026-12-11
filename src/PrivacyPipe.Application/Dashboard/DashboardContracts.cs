using PrivacyPipe.Application.Monitoring;
using PrivacyPipe.Application.Review;
using PrivacyPipe.Domain.Cases;

namespace PrivacyPipe.Application.Dashboard;

public sealed record DashboardCounts(int Profiles, int Cases, int OpenAttempts, int ClaimedOnlyRemovals,
    int VerifiedRemovals, int NoRecord, int PendingActions, int RecurringCases, int DiscoveryRuns);

public sealed record DashboardAttempt(Guid Id, int Generation, AttemptStatus Status, AttemptOutcome Outcome,
    VerificationStatus Verification, bool VerificationCurrent, DateTimeOffset UpdatedAt);

public sealed record DashboardCase(Guid Id, Guid ProfileId, string Organization, DateTimeOffset LastSeenAt,
    int Recurrences, RecurrenceFlag Flag, DashboardAttempt? Latest);

public sealed record DashboardOverview(DashboardCounts Counts, IReadOnlyList<DashboardCase> Cases,
    IReadOnlyList<PendingActionNotice> Actions, bool CasesTruncated, bool ActionsTruncated);

public sealed record DashboardHistory(Guid AttemptId, int Revision, AttemptStatus Status, AttemptOutcome Outcome,
    VerificationStatus Verification, DateTimeOffset UpdatedAt);

public sealed record DashboardCaseHistory(Guid Id, string Organization, IReadOnlyList<DashboardAttempt> Attempts,
    IReadOnlyList<DashboardHistory> History, bool Truncated);
