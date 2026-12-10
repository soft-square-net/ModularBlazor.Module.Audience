using Carter;
using Public = soft.square.net.WebApi.Modules.Audience.Web.Public;
using Subscribers = soft.square.net.WebApi.Modules.Audience.Web.Subscribers;

namespace soft.square.net.WebApi.Modules.Audience.Web;

/// <summary>
/// The module's route table, and its only Carter module (the runtime maps the Carter modules of the entry assembly,
/// under <c>/api/audience</c>). Every endpoint is listed here once, in the order of the OpenAPI document.
/// </summary>
public sealed class AudienceRoutes : ICarterModule
{
    public void AddRoutes(IEndpointRouteBuilder app)
    {
        // Anonymous, for the public site (the tenant comes from the host name or X-Tenant). Each answer is fixed text
        // or a plain problem; none reveals whether an address is known.
        var pub = app.MapGroup("/public").WithTags("Public").AddEndpointFilter<AudienceProblemsFilter>();
        Public.GetWording.Map(pub);
        Public.Subscribe.Map(pub);
        Public.Confirm.Map(pub);
        Public.Unsubscribe.Map(pub);
        Public.WithdrawAdId.Map(pub);

        // Admin: audience.read and audience.manage.
        var subscribers = app.MapGroup("/subscribers").WithTags("Subscribers").AddEndpointFilter<AudienceProblemsFilter>();
        Subscribers.List.Map(subscribers);
        Subscribers.Export.Map(subscribers);
        Subscribers.Erase.Map(subscribers);

        var log = app.MapGroup("/consent-log").WithTags("ConsentLog").AddEndpointFilter<AudienceProblemsFilter>();
        Subscribers.ConsentLog.Map(log);

        var counts = app.MapGroup("/counts").WithTags("Counts").AddEndpointFilter<AudienceProblemsFilter>();
        Subscribers.Counts.Map(counts);

        var retention = app.MapGroup("/retention").WithTags("Retention").AddEndpointFilter<AudienceProblemsFilter>();
        Subscribers.RetentionPreview.Map(retention);
    }
}
