using soft.square.net.WebApi.Modules.Audience.Core;
using soft.square.net.WebApi.Modules.Audience.UseCases.Subscribers;

namespace soft.square.net.WebApi.Modules.Audience.Web.Subscribers;

/// <summary>GET /subscribers?search=&amp;status=&amp;page=&amp;pageSize=: one page of subscribers, newest first.</summary>
public sealed class List : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapGet("/", async (ISender sender, CancellationToken ct, string? search = null, string? status = null, int page = 1, int pageSize = 20) =>
                (await sender.Send(new ListSubscribersQuery(search, status, page, pageSize), ct)).ToOkResult())
            .RequirePermission(AudiencePermissions.Read)
            .WithName("Audience_ListSubscribers")
            .WithSummary("One page of subscribers, newest first; search is a part of the email.");
}

/// <summary>GET /subscribers/export: the confirmed newsletter subscribers as CSV (emails only).</summary>
public sealed class Export : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapGet("/export", async (ISender sender, CancellationToken ct) =>
            {
                var result = await sender.Send(new ExportSubscribersQuery(), ct);
                return result.IsSuccess
                    ? (IResult)Results.File(System.Text.Encoding.UTF8.GetBytes(result.Value), "text/csv; charset=utf-8", "newsletter-subscribers.csv")
                    : result.ToProblem();
            })
            .RequirePermission(AudiencePermissions.Manage)
            .WithName("Audience_ExportSubscribers")
            .WithSummary("CSV of the confirmed newsletter subscribers: one column, email.")
            .Produces<Stream>(StatusCodes.Status200OK, "text/csv"); // a file, so the generated client returns a FileResponse (a string would be parsed as JSON)
}

/// <summary>DELETE /subscribers/{id}: erase for good (the email and tokens go; an anonymous count and the consent log stay). 204.</summary>
public sealed class Erase : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapDelete("/{id:guid}", async (Guid id, ISender sender, CancellationToken ct) =>
                (await sender.Send(new EraseSubscriberCommand(id), ct)).ToNoContentResult())
            .RequirePermission(AudiencePermissions.Manage)
            .WithName("Audience_EraseSubscriber")
            .WithSummary("Erase a subscriber permanently.");
}

/// <summary>GET /consent-log?subscriberId=&amp;kind=&amp;page=&amp;pageSize=: the consent log, newest first (no emails).</summary>
public sealed class ConsentLog : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapGet("/", async (ISender sender, CancellationToken ct, Guid? subscriberId = null, string? kind = null, int page = 1, int pageSize = 20) =>
                (await sender.Send(new ListConsentLogQuery(subscriberId, kind, page, pageSize), ct)).ToOkResult())
            .RequirePermission(AudiencePermissions.Read)
            .WithName("Audience_ListConsentLog")
            .WithSummary("The consent log: what was granted or withdrawn, with wording version and source.");
}

/// <summary>GET /retention: what the next retention run would delete (a dry run: nothing is deleted).</summary>
public sealed class RetentionPreview : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapGet("/", async (ISender sender, CancellationToken ct) =>
                (await sender.Send(new RetentionPreviewQuery(), ct)).ToOkResult())
            .RequirePermission(AudiencePermissions.Read)
            .WithName("Audience_GetRetentionPreview")
            .WithSummary("Dry run of the retention job: how many closed readers and consent log lines are past the retention period. Deletes nothing.");
}

/// <summary>GET /counts: sign-ups by status, erased count, consents in force.</summary>
public sealed class Counts : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapGet("/", async (ISender sender, CancellationToken ct) =>
                (await sender.Send(new GetCountsQuery(), ct)).ToOkResult())
            .RequirePermission(AudiencePermissions.Read)
            .WithName("Audience_GetCounts")
            .WithSummary("Counts of subscribers by status and of the consents in force.");
}
