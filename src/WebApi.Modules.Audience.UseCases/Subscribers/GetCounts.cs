using soft.square.net.WebApi.Modules.Audience.Core;

namespace soft.square.net.WebApi.Modules.Audience.UseCases.Subscribers;

/// <summary>The counts: sign-ups by status (erased are only a number) and the consents in force.</summary>
public sealed record GetCountsQuery : IQuery<Result<AudienceCounts>>;

public sealed class GetCountsHandler(IAudienceStore store) : IQueryHandler<GetCountsQuery, Result<AudienceCounts>>
{
    public async ValueTask<Result<AudienceCounts>> Handle(GetCountsQuery query, CancellationToken ct) => await store.CountsAsync(ct);
}
