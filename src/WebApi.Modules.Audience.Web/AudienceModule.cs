using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using soft.square.net.WebApi.Contracts;
using soft.square.net.WebApi.Modules.Audience.Web.Configurations;

namespace soft.square.net.WebApi.Modules.Audience.Web;

/// <summary>
/// The module: its manifest (id, name, version, route prefix, default settings, permissions) and its services.
/// This is the composition root: the runtime creates it, reads the manifest and calls <see cref="ConfigureServices"/>
/// on the module's own container; the endpoints are in <see cref="AudienceRoutes"/>, mapped under <c>/api/audience</c>.
/// Tenant data, schema "audience".
/// </summary>
public sealed class AudienceModule : IRuntimeModule
{
    public ModuleManifest Manifest { get; } = new("audience", "Audience", "0.1.0", "audience")
    {
        Description = "Audience: newsletter sign-up with double opt-in and an optional, separate consent to use the email as an anonymous ad ID (UID2). Subscribers, consent log, unsubscribe and erase.",
        // Audience:TokenKey is deliberately absent: it has no default and is set per environment (at least 32 random characters).
        DefaultSettings = new Dictionary<string, string?>
        {
            ["Audience:ConfirmationHours"] = "48",
            ["Audience:UnconfirmedRetentionDays"] = "7",
            ["Audience:ConsentRetentionMonths"] = "24",
            ["Audience:RetentionDryRun"] = "false",
            ["Audience:SweepInterval"] = "01:00:00",
            ["Audience:SubscribeIpPerHour"] = "10",
            ["Audience:SubscribeEmailPerHour"] = "3",
            ["Audience:ConfirmationCooldownMinutes"] = "5",
            ["Audience:SiteBaseUrl"] = "",
            ["Audience:ConfirmPath"] = "/newsletter/confirm?token={token}&lang={lang}",
            ["Audience:UnsubscribePath"] = "/newsletter/unsubscribe?token={token}&lang={lang}",
            ["Audience:ClientIpHeader"] = "",
            ["Audience:LogMailLinks"] = "false",
            ["Audience:MaxPageSize"] = "100"
        },
        Permissions = AudiencePermissions.All
    };

    public void ConfigureServices(IServiceCollection services, IConfiguration settings) => services.AddServiceConfigs(settings);
}
