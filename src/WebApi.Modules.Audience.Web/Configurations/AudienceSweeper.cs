using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Modules.Audience.UseCases;
using soft.square.net.WebApi.Modules.Audience.UseCases.Subscribers;

namespace soft.square.net.WebApi.Modules.Audience.Web.Configurations;

/// <summary>
/// The retention job: every <see cref="AudienceOptions.SweepInterval"/> (starting a minute after the module loads) it
/// deletes, in every active tenant, the sign-ups never confirmed within the retention period. The runtime starts it with
/// the module and stops it before an unload. Every replica runs it; a second run finds nothing left. Logs counts and
/// tenant ids only. Takes <see cref="ILoggerFactory"/>, not <c>ILogger&lt;T&gt;</c>, so the host caches no module type.
/// </summary>
internal sealed class AudienceSweeper(IServiceProvider services, ITenantDirectory tenants, IOptions<AudienceOptions> options, TimeProvider clock,
    ILoggerFactory loggers) : BackgroundService
{
    private readonly ILogger _log = loggers.CreateLogger("soft.square.net.WebApi.Modules.Audience.Sweeper");

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = options.Value.SweepInterval;
        if (interval <= TimeSpan.Zero) return;
        var wait = interval < TimeSpan.FromMinutes(1) ? interval : TimeSpan.FromMinutes(1);
        try
        {
            while (true)
            {
                await Task.Delay(wait, clock, stoppingToken);
                await SweepAllAsync(stoppingToken);
                wait = interval;
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
    }

    private async Task SweepAllAsync(CancellationToken ct)
    {
        foreach (var tenant in tenants.All.Where(t => t.IsActive))
        {
            try
            {
                await using var scope = services.CreateTenantScope(tenant);
                var result = await scope.ServiceProvider.GetRequiredService<ISender>().Send(new PurgeUnconfirmedCommand(), ct);
                if (result.IsSuccess && result.Value > 0)
                    _log.LogInformation("Audience retention of {Tenant}: {Count} unconfirmed sign-ups deleted.", tenant.Id, result.Value);
            }
            catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                _log.LogWarning(e, "Audience retention of {Tenant} failed; it runs again in {Interval}.", tenant.Id, options.Value.SweepInterval);
            }
        }
    }
}
