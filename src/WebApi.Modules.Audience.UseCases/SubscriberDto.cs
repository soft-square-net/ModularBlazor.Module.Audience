using soft.square.net.WebApi.Modules.Audience.Core;
using soft.square.net.WebApi.Modules.Audience.Core.SubscriberAggregate;

namespace soft.square.net.WebApi.Modules.Audience.UseCases;

/// <summary>A subscriber as an admin sees one (the email is shown to people with audience.read only).</summary>
public sealed record SubscriberDto(Guid Id, string Email, string Status, string Language, DateTimeOffset CreatedAt,
    DateTimeOffset? ConfirmedAt, DateTimeOffset? UnsubscribedAt, bool NewsletterActive, bool AdIdActive)
{
    public static SubscriberDto From(Subscriber s) => new(s.Id, s.Email, s.Status.ToString().ToLowerInvariant(), s.Language, s.CreatedAt,
        s.ConfirmedAt, s.UnsubscribedAt, s.HasActive(ConsentKind.Newsletter), s.HasActive(ConsentKind.AdId));
}

public sealed record SubscriberPage(IReadOnlyList<SubscriberDto> Items, int Page, int PageSize, int Total);

/// <summary>One line of the consent log (no email: a subscriber is an id).</summary>
public sealed record ConsentLogDto(Guid Id, Guid SubscriberId, string Kind, string Event, string WordingVersion, string Source, DateTimeOffset At)
{
    public static ConsentLogDto From(ConsentLogEntry e) => new(e.Id, e.SubscriberId, e.Kind, e.Event.ToString().ToLowerInvariant(), e.WordingVersion, e.Source, e.At);
}

public sealed record ConsentLogPage(IReadOnlyList<ConsentLogDto> Items, int Page, int PageSize, int Total);

public static class AudienceResults
{
    public static Result CheckPage(int page, int pageSize, int maxPageSize) =>
        page < 1 ? Result.Invalid(new ValidationError(nameof(page), "The page starts at 1."))
        : pageSize < 1 || pageSize > maxPageSize ? Result.Invalid(new ValidationError(nameof(pageSize), $"The page size is 1 to {maxPageSize}."))
        : Result.Success();
}
