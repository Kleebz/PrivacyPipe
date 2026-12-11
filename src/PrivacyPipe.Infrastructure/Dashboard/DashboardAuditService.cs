using Microsoft.EntityFrameworkCore;
using PrivacyPipe.Domain.Profiles;
using PrivacyPipe.Infrastructure.Audit;
using PrivacyPipe.Infrastructure.Persistence;

namespace PrivacyPipe.Infrastructure.Dashboard;

public sealed record AuditNotice(string Operation, string Outcome, DateTimeOffset At);
public sealed class DashboardAuditService(PrivacyPipeDbContext db)
{
    public async Task<IReadOnlyList<AuditNotice>> ListAsync(OperatorId owner, CancellationToken ct)
    {
        var rows = await db.Set<AccessAuditRow>().AsNoTracking().Where(row => row.OperatorId == owner.Value)
            .OrderByDescending(row => row.OccurredAt).ThenBy(row => row.Id).Take(100).Select(row =>
                new { row.Operation, row.Outcome, row.OccurredAt }).ToListAsync(ct);
        return rows.Select(row => new AuditNotice(row.Operation.ToString(), row.Outcome.ToString(), row.OccurredAt)).ToArray();
    }
}
