using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using soft.square.net.WebApi.Modules.Audience.Infrastructure;
using soft.square.net.WebApi.Modules.Audience.UseCases;
using soft.square.net.WebApi.Modules.Audience.UseCases.Mail;
using soft.square.net.WebApi.Modules.Audience.UseCases.Security;
using soft.square.net.WebApi.Modules.Audience.UseCases.Subscribers;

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
        services.AddScoped<RetentionPurger>();

        // The platform's mail (ITransactionalMail, from the host) when the host has it; else the logging fake, which sends nothing.
        services.AddScoped<LoggingAudienceMailer>();
        services.AddScoped<IAudienceMailer>(sp => sp.GetService<soft.square.net.WebApi.Contracts.Mail.ITransactionalMail>() is { } mail
            ? ActivatorUtilities.CreateInstance<PlatformAudienceMailer>(sp, mail)
            : sp.GetRequiredService<LoggingAudienceMailer>());

        // Retention: deletes sign-ups never confirmed within 7 days.
        services.AddHostedService<AudienceSweeper>();

        services.AddMediatorSourceGen();
        return services;
    }
}
