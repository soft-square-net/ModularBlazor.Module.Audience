using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Modules.Audience.Core.SubscriberAggregate;
using soft.square.net.WebApi.Modules.Audience.Core.SubscriberAggregate.Specifications;

namespace soft.square.net.WebApi.Modules.Audience.UseCases.Subscribers;

/// <summary>One page of subscribers (not the erased), newest first; <c>Search</c> is a part of the email, <c>Status</c> one of pending, confirmed, unsubscribed.</summary>
public sealed record ListSubscribersQuery(string? Search = null, string? Status = null, int Page = 1, int PageSize = 20) : IQuery<Result<SubscriberPage>>;

public sealed class ListSubscribersHandler(IReadRepository<Subscriber> subscribers, IOptions<AudienceOptions> options)
    : IQueryHandler<ListSubscribersQuery, Result<SubscriberPage>>
{
    public async ValueTask<Result<SubscriberPage>> Handle(ListSubscribersQuery query, CancellationToken ct)
    {
        var paging = AudienceResults.CheckPage(query.Page, query.PageSize, options.Value.MaxPageSize);
        if (!paging.IsSuccess) return paging.As<SubscriberPage>();

        SubscriberStatus? status = null;
        if (!string.IsNullOrWhiteSpace(query.Status))
        {
            if (!Enum.TryParse<SubscriberStatus>(query.Status, true, out var parsed) || parsed == SubscriberStatus.Erased)
                return Result<SubscriberPage>.Invalid(new ValidationError(nameof(query.Status), "The status is pending, confirmed or unsubscribed."));
            status = parsed;
        }

        var items = await subscribers.ListAsync(new SubscribersPageSpec(query.Search, status, query.Page, query.PageSize), ct);
        var total = await subscribers.CountAsync(new SubscribersCountSpec(query.Search, status), ct);
        return new SubscriberPage([.. items.Select(SubscriberDto.From)], query.Page, query.PageSize, total);
    }
}
