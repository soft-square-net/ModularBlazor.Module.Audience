using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Modules.Audience.UseCases.Public;
using soft.square.net.WebApi.Modules.Audience.UseCases.Security;

namespace soft.square.net.WebApi.Modules.Audience.Web.Public;

/// <summary>The one answer of every accepted sign-up.</summary>
public sealed record SubscribeAccepted(string Status);

/// <summary>
/// POST /public/subscribe: the sign-up form's call. Anonymous. Always 202 with the same body, whatever is known about
/// the address; 429 only past the per-client limit. The client address is held in memory, hashed, for the limit and
/// nowhere else.
/// </summary>
public sealed class Subscribe : IEndpoint
{
    /// <summary>The request body. <c>adId</c> is allowed only with <c>newsletter</c>; neither has a default of yes.</summary>
    public sealed record Request(string? Email, string? Language, bool Newsletter, bool AdId, string? WordingVersion = null);

    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapPost("/subscribe", HandleAsync)
            .AllowAnonymous()
            .WithName("Audience_Subscribe")
            .WithSummary("Sign up for the newsletter (double opt-in), optionally with the ad-ID consent. Always 202.");

    private static async Task<Results<Accepted<SubscribeAccepted>, ProblemHttpResult>> HandleAsync(
        Request request, HttpContext http, ISender sender, SlidingWindowLimiter limiter, IOptions<UseCases.AudienceOptions> options, CancellationToken ct)
    {
        var header = options.Value.ClientIpHeader;
        var client = (!string.IsNullOrWhiteSpace(header) && http.Request.Headers[header].FirstOrDefault() is { Length: > 0 and <= 64 } forwarded
                         ? forwarded : http.Connection.RemoteIpAddress?.ToString()) ?? "unknown";
        if (!limiter.TryAcquire("subscribe-ip", client, options.Value.SubscribeIpPerHour, TimeSpan.FromHours(1)))
            return TypedResults.Problem("Too many requests; try again later.", statusCode: StatusCodes.Status429TooManyRequests);

        var result = await sender.Send(new SubscribeCommand(request.Email, request.Language, request.Newsletter, request.AdId, request.WordingVersion), ct);
        return result.IsSuccess ? TypedResults.Accepted((string?)null, new SubscribeAccepted("check-your-email")) : result.ToProblem();
    }
}

/// <summary>GET /public/wording?lang=: the consent texts a sign-up form must show, with their version (anonymous; short cache).</summary>
public sealed class GetWording : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapGet("/wording", async (HttpContext http, ISender sender, CancellationToken ct, string? lang = null) =>
            {
                http.Response.Headers.CacheControl = "public, max-age=60";
                return (await sender.Send(new GetWordingQuery(lang), ct)).ToOkResult();
            })
            .AllowAnonymous()
            .WithName("Audience_GetWording")
            .WithSummary("The consent wording in force (a draft until approved) and its version, for the sign-up form.");
}

/// <summary>GET /public/confirm?token=: the double opt-in link (single use, 48 hours). 200 with what was confirmed, 400 for a bad, used or expired link.</summary>
public sealed class Confirm : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapGet("/confirm", async (string? token, ISender sender, CancellationToken ct) =>
                (await sender.Send(new ConfirmCommand(token), ct)).ToOkResult())
            .AllowAnonymous()
            .WithName("Audience_Confirm")
            .WithSummary("Confirm a sign-up with the token from the mail; grants the consents that were asked for.");
}

/// <summary>POST /public/unsubscribe?token=: the link in every mail. 204; withdraws the newsletter and the ad-ID consent.</summary>
public sealed class Unsubscribe : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapPost("/unsubscribe", async (string? token, ISender sender, CancellationToken ct) =>
                (await sender.Send(new UnsubscribeCommand(token), ct)).ToNoContentResult())
            .AllowAnonymous()
            .WithName("Audience_Unsubscribe")
            .WithSummary("Unsubscribe and withdraw every consent, with the token from any mail.");
}

/// <summary>POST /public/withdraw-ad-id?token=: withdraws only the ad-ID (UID2) consent. 204.</summary>
public sealed class WithdrawAdId : IEndpoint
{
    public static RouteHandlerBuilder Map(IEndpointRouteBuilder group) =>
        group.MapPost("/withdraw-ad-id", async (string? token, ISender sender, CancellationToken ct) =>
                (await sender.Send(new WithdrawAdIdCommand(token), ct)).ToNoContentResult())
            .AllowAnonymous()
            .WithName("Audience_WithdrawAdId")
            .WithSummary("Withdraw the ad-ID (UID2) consent only, with the token from any mail.");
}
