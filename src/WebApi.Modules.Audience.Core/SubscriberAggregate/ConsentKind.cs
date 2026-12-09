namespace soft.square.net.WebApi.Modules.Audience.Core.SubscriberAggregate;

/// <summary>The two consents, always separate records and never implied by each other's absence.</summary>
public static class ConsentKind
{
    /// <summary>The newsletter by email.</summary>
    public const string Newsletter = "newsletter";

    /// <summary>Use the email as an anonymous ad ID (UID2): the browser hashes it, bidders never see it.</summary>
    public const string AdId = "ad-id";

    /// <summary>A log row about the whole subscriber (the erase).</summary>
    public const string All = "all";

    public static readonly IReadOnlyList<string> Kinds = [Newsletter, AdId];
}

public enum SubscriberStatus
{
    /// <summary>Signed up, the confirmation link not used yet (deleted after the retention period).</summary>
    Pending = 0,
    Confirmed = 1,
    Unsubscribed = 2,
    /// <summary>The email is gone for good; the row only keeps an anonymous count.</summary>
    Erased = 3
}

public enum ConsentEvent
{
    Granted = 0,
    Withdrawn = 1,
    Erased = 2
}
