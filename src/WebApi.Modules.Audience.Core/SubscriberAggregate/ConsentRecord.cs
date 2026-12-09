namespace soft.square.net.WebApi.Modules.Audience.Core.SubscriberAggregate;

/// <summary>
/// One consent of one subscriber, as a record of its own: what was asked (<see cref="Kind"/>, the wording version
/// shown, where from), when it was given (<see cref="GrantedAt"/>, set only by the confirmation) and when it was
/// taken back. A row without <see cref="GrantedAt"/> is a request still waiting for the confirmation: it is not a
/// consent. A new grant after a withdrawal is a new row, so the history stays.
/// </summary>
public sealed class ConsentRecord
{
    private ConsentRecord() { } // EF Core

    internal ConsentRecord(string kind, string wordingVersion, string source, DateTimeOffset requestedAt)
    {
        Kind = kind;
        WordingVersion = wordingVersion;
        Source = source;
        RequestedAt = requestedAt;
    }

    public int Id { get; private set; }
    public string Kind { get; private set; } = "";
    public string WordingVersion { get; private set; } = "";
    public string Source { get; private set; } = "";
    public DateTimeOffset RequestedAt { get; private set; }
    public DateTimeOffset? GrantedAt { get; private set; }
    public DateTimeOffset? WithdrawnAt { get; private set; }

    /// <summary>Given and not taken back.</summary>
    public bool IsActive => GrantedAt is not null && WithdrawnAt is null;

    /// <summary>Asked for, not confirmed yet.</summary>
    public bool IsPending => GrantedAt is null && WithdrawnAt is null;

    internal void Refresh(string wordingVersion, string source, DateTimeOffset now)
    {
        WordingVersion = wordingVersion;
        Source = source;
        RequestedAt = now;
    }

    internal void Grant(DateTimeOffset now) => GrantedAt = now;

    internal void Withdraw(DateTimeOffset now) => WithdrawnAt = now;
}
