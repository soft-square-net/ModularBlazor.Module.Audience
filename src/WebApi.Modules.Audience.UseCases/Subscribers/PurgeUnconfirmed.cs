using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Modules.Audience.Core;
using soft.square.net.WebApi.Modules.Audience.Core.SubscriberAggregate;
using soft.square.net.WebApi.Modules.Audience.Core.SubscriberAggregate.Specifications;

namespace soft.square.net.WebApi.Modules.Audience.UseCases.Subscribers;

/// <summary>
/// The retention job's work for one tenant: deletes the sign-ups that were never confirmed within the retention period
/// (7 days by default). They never held a consent, so no log row is written and nothing is kept.
/// </summary>
public sealed record PurgeUnconfirmedCommand : ICommand<Result<int>>;

public sealed class PurgeUnconfirmedHandler(IRepository<Subscriber> subscribers, IOptions<AudienceOptions> options, TimeProvider clock)
    : ICommandHandler<PurgeUnconfirmedCommand, Result<int>>
{
    public async ValueTask<Result<int>> Handle(PurgeUnconfirmedCommand command, CancellationToken ct)
    {
        var cutoff = clock.GetUtcNow().AddDays(-Math.Max(1, options.Value.UnconfirmedRetentionDays));
        var stale = await subscribers.ListAsync(new StaleUnconfirmedSpec(cutoff), ct);
        if (stale.Count == 0) return 0;
        await subscribers.DeleteRangeAsync(stale, ct);
        return stale.Count;
    }
}
