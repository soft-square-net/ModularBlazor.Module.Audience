using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using soft.square.net.WebApi.Modules.Audience.Infrastructure;
using soft.square.net.WebApi.Modules.Audience.UseCases;
using soft.square.net.WebApi.Modules.Audience.UseCases.Mail;
using soft.square.net.WebApi.Modules.Audience.UseCases.Security;

namespace soft.square.net.WebApi.Modules.Audience.Web.Configurations;

public static class ServiceConfigs
{
    /// <summary>
    /// Everything the module registers, in the module's own container (never the host's): settings, data access, the
    /// token signer, the rate limiter, the mailer and the mediator with every handler.
    /// </summary>
    public static IServiceCollection AddServiceConfigs(this IServiceCollection services, IConfiguration settings)
    {
        services.Configure<AudienceOptions>(settings.GetSection("Audience"));
        services.AddInfrastructureServices();

        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<SlidingWindowLimiter>();
        services.AddScoped<AudienceTokens>();
        services.AddScoped<MailLinks>();

        // The development fake. TODO: replace it with the real sender (the platform's mail module) before any public use.
        services.AddScoped<IAudienceMailer, LoggingAudienceMailer>();

        // Retention: deletes sign-ups never confirmed within 7 days.
        services.AddHostedService<AudienceSweeper>();

        services.AddMediatorSourceGen();
        return services;
    }
}
