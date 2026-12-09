using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using soft.square.net.WebApi.Contracts;
using soft.square.net.WebApi.Contracts.Providers;
using soft.square.net.WebApi.Modules.Audience.UseCases.Packs;
using soft.square.net.WebApi.Modules.Audience.Web.Configurations;

namespace soft.square.net.WebApi.Modules.Audience.Web;

/// <summary>
/// The module: its manifest (id, name, version, route prefix, default settings, permissions) and its services.
/// This is the composition root (the Ardalis template's Program.cs): the runtime creates it, reads the manifest and
/// calls <see cref="ConfigureServices"/> on the module's own container; the endpoints are in
/// <see cref="AudienceRoutes"/>, mapped under <c>/api/audience</c>. Tenant data, schema "audience".
/// </summary>
public sealed class AudienceModule : IRuntimeModule
{
    public ModuleManifest Manifest { get; } = new("audience", "Audience", "0.1.0", "audience")
    {
        Description = "Audience: notes per tenant (the template's example; replace with the module's own features).",
        DefaultSettings = new Dictionary<string, string?> { ["Audience:MaxPageSize"] = "100" },
        Permissions = AudiencePermissions.All,
        // Integration event patterns this module handles: the host binds the module's queue to them at install.
        Subscriptions = AudienceEvents.Subscriptions,
        // Live topic kinds (audience:note:{id}) and the permission a browser needs to subscribe to one.
        LiveTopics = AudienceEvents.LiveTopicKinds,
        // Notes in configuration packs (the key is the module id); ServiceConfigs registers the contributor.
        Providers = [new ModuleProvider(ProviderContracts.ConfigurationPack, NotePackContributor.ModuleKey)]
    };

    public void ConfigureServices(IServiceCollection services, IConfiguration settings) => services.AddServiceConfigs(settings);
}
