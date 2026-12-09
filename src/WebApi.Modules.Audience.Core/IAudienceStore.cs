using soft.square.net.WebApi.Modules.Audience.Core.SubscriberAggregate;

namespace soft.square.net.WebApi.Modules.Audience.Core;

/// <summary>
/// What the repositories do not cover. <see cref="AddLog"/> adds a consent log row to the unit of work without saving:
/// the use case then saves the subscriber, and both land in one save (the platform's repositories save through the
/// same context).
/// </summary>
public interface IAudienceStore
{
    void AddLog(IEnumerable<ConsentLogEntry> entries);

    Task<AudienceCounts> CountsAsync(CancellationToken ct);
}

/// <summary>The numbers of the admin summary. Nothing here identifies anyone.</summary>
public sealed record AudienceCounts(int Pending, int Confirmed, int Unsubscribed, int Erased, int NewsletterActive, int AdIdActive);
