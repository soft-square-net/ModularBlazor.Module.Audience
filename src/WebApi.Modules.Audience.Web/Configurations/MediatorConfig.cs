using Microsoft.Extensions.DependencyInjection;
using soft.square.net.WebApi.Modules.Audience.UseCases.Behaviors;
using soft.square.net.WebApi.Modules.Audience.UseCases.Public;

namespace soft.square.net.WebApi.Modules.Audience.Web.Configurations;

public static class MediatorConfig
{
    /// <summary>
    /// The module's mediator. Mediator's source generator writes the handler table into this assembly at compile time
    /// (no reflection, no static caches outside the module), and AddMediator registers it in the module's container,
    /// so it unloads with the module. Each module has its own mediator; modules never send each other messages.
    /// </summary>
    public static IServiceCollection AddMediatorSourceGen(this IServiceCollection services)
    {
        services.AddMediator(options =>
        {
            // Scoped: handlers use the request's tenant DbContext.
            options.ServiceLifetime = ServiceLifetime.Scoped;

            // One type from each assembly that holds handlers (UseCases).
            options.Assemblies = [typeof(SubscribeCommand)];

            // Order matters: the first runs outermost. The logging behaviour logs the message type only, never its data.
            options.PipelineBehaviors = [typeof(LoggingBehavior<,>)];
        });
        return services;
    }
}
