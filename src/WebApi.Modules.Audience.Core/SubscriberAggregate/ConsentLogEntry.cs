namespace soft.square.net.WebApi.Modules.Audience.Core.SubscriberAggregate;

/// <summary>
/// One line of the append-only consent log: what happened to which consent, with the wording version and the source.
/// It never holds the email (a subscriber is only an id), so it survives an erase as the proof of what was agreed.
/// </summary>
public sealed class ConsentLogEntry : IAggregateRoot, ITenantOwned
{
    private ConsentLogEntry() { } // EF Core

    public ConsentLogEntry(Guid subscriberId, string kind, ConsentEvent @event, string wordingVersion, string source, DateTimeOffset at)
    {
        Id = Guid.NewGuid();
        SubscriberId = subscriberId;
        Kind = kind;
        Event = @event;
        WordingVersion = wordingVersion;
        Source = source;
        At = at;
    }

    public Guid Id { get; private set; }
    public string TenantId { get; set; } = "";
    public Guid SubscriberId { get; private set; }
    public string Kind { get; private set; } = "";
    public ConsentEvent Event { get; private set; }
    public string WordingVersion { get; private set; } = "";
    public string Source { get; private set; } = "";
    public DateTimeOffset At { get; private set; }
}
