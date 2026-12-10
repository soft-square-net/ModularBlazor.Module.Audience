namespace soft.square.net.WebApi.Modules.Audience.Core.SubscriberAggregate.Specifications;

/// <summary>The subscriber with this normalised email (the tenant filter applies).</summary>
public sealed class SubscriberByEmailSpec : Specification<Subscriber>
{
    public SubscriberByEmailSpec(string normalizedEmail) =>
        Query.Where(s => s.Email == normalizedEmail).Include(s => s.Consents);
}

public sealed class SubscriberByIdSpec : Specification<Subscriber>
{
    public SubscriberByIdSpec(Guid id) => Query.Where(s => s.Id == id).Include(s => s.Consents);
}

/// <summary>One page of subscribers, newest first, filtered by status and by a part of the email. Erased rows are only counted, never listed.</summary>
public sealed class SubscribersPageSpec : Specification<Subscriber>
{
    public SubscribersPageSpec(string? search, SubscriberStatus? status, int page, int pageSize, bool paged = true)
    {
        Filter(Query, search, status);
        Query.Include(s => s.Consents).OrderByDescending(s => s.CreatedAt).ThenBy(s => s.Id);
        if (paged) Query.Skip((page - 1) * pageSize).Take(pageSize);
    }

    internal static void Filter(ISpecificationBuilder<Subscriber> query, string? search, SubscriberStatus? status)
    {
        query.Where(s => s.Status != SubscriberStatus.Erased);
        if (status is { } st) query.Where(s => s.Status == st);
        if (EmailAddress.Normalize(search) is { } exact) query.Where(s => s.Email == exact);
        else if (!string.IsNullOrWhiteSpace(search))
        {
            var part = search.Trim().ToLowerInvariant();
            query.Where(s => s.Email.Contains(part));
        }
    }
}

/// <summary>The same filter without paging or includes, for the total.</summary>
public sealed class SubscribersCountSpec : Specification<Subscriber>
{
    public SubscribersCountSpec(string? search, SubscriberStatus? status) => SubscribersPageSpec.Filter(Query, search, status);
}

/// <summary>Everyone who is confirmed and has the newsletter in force (the CSV export), by email.</summary>
public sealed class NewsletterSubscribersSpec : Specification<Subscriber>
{
    public NewsletterSubscribersSpec() =>
        Query.Where(s => s.Status == SubscriberStatus.Confirmed && s.Consents.Any(c => c.Kind == ConsentKind.Newsletter && c.GrantedAt != null && c.WithdrawnAt == null))
            .OrderBy(s => s.Email);
}

/// <summary>Never-confirmed sign-ups older than the cutoff: the retention job deletes them.</summary>
public sealed class StaleUnconfirmedSpec : Specification<Subscriber>
{
    public StaleUnconfirmedSpec(DateTimeOffset cutoff) =>
        Query.Where(s => s.Status == SubscriberStatus.Pending && s.CreatedAt < cutoff).Include(s => s.Consents);
}

/// <summary>
/// Readers whose relationship ended (unsubscribed or erased) before the cutoff: the retention job deletes them with their consents
/// and consent log lines. Anyone with a consent still in force has a different status and is never listed.
/// </summary>
public sealed class ClosedBeforeSpec : Specification<Subscriber>
{
    public ClosedBeforeSpec(DateTimeOffset cutoff) =>
        Query.Where(s => (s.Status == SubscriberStatus.Unsubscribed || s.Status == SubscriberStatus.Erased)
                         && (s.ErasedAt ?? s.UnsubscribedAt) != null && (s.ErasedAt ?? s.UnsubscribedAt) < cutoff);
}

/// <summary>One page of the consent log, newest first, optionally of one subscriber and one kind.</summary>
public sealed class ConsentLogPageSpec : Specification<ConsentLogEntry>
{
    public ConsentLogPageSpec(Guid? subscriberId, string? kind, int page, int pageSize, bool paged = true)
    {
        if (subscriberId is { } id) Query.Where(e => e.SubscriberId == id);
        if (!string.IsNullOrWhiteSpace(kind)) Query.Where(e => e.Kind == kind);
        Query.OrderByDescending(e => e.At).ThenBy(e => e.Id);
        if (paged) Query.Skip((page - 1) * pageSize).Take(pageSize);
    }
}
