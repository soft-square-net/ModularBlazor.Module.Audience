using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Modules.Audience.Core.SubscriberAggregate;
using soft.square.net.WebApi.Modules.Audience.Core.SubscriberAggregate.Specifications;

namespace soft.square.net.WebApi.Modules.Audience.UseCases.Subscribers;

/// <summary>One page of the consent log, newest first, of one subscriber (by id) and/or one kind (newsletter, ad-id, all).</summary>
public sealed record ListConsentLogQuery(Guid? SubscriberId = null, string? Kind = null, int Page = 1, int PageSize = 20) : IQuery<Result<ConsentLogPage>>;

public sealed class ListConsentLogHandler(IReadRepository<ConsentLogEntry> log, IOptions<AudienceOptions> options)
    : IQueryHandler<ListConsentLogQuery, Result<ConsentLogPage>>
{
    public async ValueTask<Result<ConsentLogPage>> Handle(ListConsentLogQuery query, CancellationToken ct)
    {
        var paging = AudienceResults.CheckPage(query.Page, query.PageSize, options.Value.MaxPageSize);
        if (!paging.IsSuccess) return paging.As<ConsentLogPage>();

        var items = await log.ListAsync(new ConsentLogPageSpec(query.SubscriberId, query.Kind, query.Page, query.PageSize), ct);
        var total = await log.CountAsync(new ConsentLogPageSpec(query.SubscriberId, query.Kind, 1, 1, paged: false), ct);
        return new ConsentLogPage([.. items.Select(ConsentLogDto.From)], query.Page, query.PageSize, total);
    }
}
