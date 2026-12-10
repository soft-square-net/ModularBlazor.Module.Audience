using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Modules.Audience.Core;
using soft.square.net.WebApi.Modules.Audience.Core.SubscriberAggregate;
using soft.square.net.WebApi.Modules.Audience.Core.SubscriberAggregate.Specifications;

namespace soft.square.net.WebApi.Modules.Audience.UseCases.Subscribers;

/// <summary>
/// What a retention run did, or would do (<see cref="DryRun"/>): readers deleted with their consent records, and consent log
/// lines deleted. No address, no id: only numbers. <see cref="Cutoff"/> is null when the rule is off (a period of zero keeps everything).
/// </summary>
public sealed record RetentionReport(DateTimeOffset? Cutoff, int Subscribers, int LogEntries, bool DryRun);

/// <summary>
/// The consent-log retention rule, for one tenant: a reader who unsubscribed or was erased more than
/// <see cref="AudienceOptions.ConsentRetentionMonths"/> months ago is deleted entirely: the address (or the erase placeholder), the
/// consent records (cascade) and the consent log lines. Readers with a consent in force are never listed. The email hash of the
/// ad ID is not stored by the server at all (it lives in the reader's browser), so there is nothing of it to purge here.
/// </summary>
public sealed class RetentionPurger(IRepository<Subscriber> subscribers, IAudienceStore store, IOptions<AudienceOptions> options, TimeProvider clock)
{
    /// <param name="dryRun">true: only count; null: follow <see cref="AudienceOptions.RetentionDryRun"/>.</param>
    public async Task<RetentionReport> RunAsync(bool? dryRun, CancellationToken ct)
    {
        var dry = dryRun ?? options.Value.RetentionDryRun;
        var months = options.Value.ConsentRetentionMonths;
        if (months <= 0) return new RetentionReport(null, 0, 0, dry);

        var cutoff = clock.GetUtcNow().AddMonths(-months);
        var closed = await subscribers.ListAsync(new ClosedBeforeSpec(cutoff), ct);
        if (closed.Count == 0) return new RetentionReport(cutoff, 0, 0, dry);

        var ids = closed.Select(s => s.Id).ToList();
        if (dry) return new RetentionReport(cutoff, closed.Count, await store.CountLogAsync(ids, ct), true);

        var lines = await store.DeleteLogAsync(ids, ct);
        await subscribers.DeleteRangeAsync(closed, ct);
        return new RetentionReport(cutoff, closed.Count, lines, false);
    }
}

/// <summary>The scheduled job's work for one tenant (also what the admin "run now" would call).</summary>
public sealed record PurgeExpiredCommand : ICommand<Result<RetentionReport>>;

public sealed class PurgeExpiredHandler(RetentionPurger purger) : ICommandHandler<PurgeExpiredCommand, Result<RetentionReport>>
{
    public async ValueTask<Result<RetentionReport>> Handle(PurgeExpiredCommand command, CancellationToken ct) => await purger.RunAsync(null, ct);
}

/// <summary>The dry-run count for the admin: what the next run would delete, whatever <c>RetentionDryRun</c> says. Deletes nothing.</summary>
public sealed record RetentionPreviewQuery : IQuery<Result<RetentionReport>>;

public sealed class RetentionPreviewHandler(RetentionPurger purger) : IQueryHandler<RetentionPreviewQuery, Result<RetentionReport>>
{
    public async ValueTask<Result<RetentionReport>> Handle(RetentionPreviewQuery query, CancellationToken ct) => await purger.RunAsync(true, ct);
}
