using Microsoft.EntityFrameworkCore;
using soft.square.net.WebApi.Modules.Audience.Core;
using soft.square.net.WebApi.Modules.Audience.Core.SubscriberAggregate;

namespace soft.square.net.WebApi.Modules.Audience.Infrastructure.Data;

/// <summary><see cref="IAudienceStore"/> over the module's context, the one its repositories save through.</summary>
public sealed class AudienceStore(AudienceDbContext db) : IAudienceStore
{
    public void AddLog(IEnumerable<ConsentLogEntry> entries) => db.ConsentLog.AddRange(entries);

    public async Task<AudienceCounts> CountsAsync(CancellationToken ct)
    {
        var byStatus = await db.Subscribers.AsNoTracking().GroupBy(s => s.Status).Select(g => new { Status = g.Key, N = g.Count() }).ToListAsync(ct);
        int Of(SubscriberStatus s) => byStatus.FirstOrDefault(x => x.Status == s)?.N ?? 0;

        // Consents in force (an erase drops a subscriber's consents with the rest).
        var active = await db.Consents.AsNoTracking()
            .Where(c => c.GrantedAt != null && c.WithdrawnAt == null)
            .GroupBy(c => c.Kind).Select(g => new { Kind = g.Key, N = g.Count() }).ToListAsync(ct);
        int Active(string kind) => active.FirstOrDefault(x => x.Kind == kind)?.N ?? 0;

        return new AudienceCounts(Of(SubscriberStatus.Pending), Of(SubscriberStatus.Confirmed), Of(SubscriberStatus.Unsubscribed),
            Of(SubscriberStatus.Erased), Active(ConsentKind.Newsletter), Active(ConsentKind.AdId));
    }
}
