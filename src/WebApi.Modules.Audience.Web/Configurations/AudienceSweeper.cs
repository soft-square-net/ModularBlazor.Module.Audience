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
/// deletes, in every active tenant, the sign-ups never confirmed within the retention period and the readers whose relationship ended more than <see cref="AudienceOptions.ConsentRetentionMonths"/> months ago (or only counts them: <see cref="AudienceOptions.RetentionDryRun"/>). The runtime starts it with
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
                var sender = scope.ServiceProvider.GetRequiredService<ISender>();
                var result = await sender.Send(new PurgeUnconfirmedCommand(), ct);
                if (result.IsSuccess && result.Value > 0)
                    _log.LogInformation("Audience retention of {Tenant}: {Count} unconfirmed sign-ups deleted.", tenant.Id, result.Value);

                var expired = await sender.Send(new PurgeExpiredCommand(), ct);
                if (expired.IsSuccess && expired.Value is { Subscribers: > 0 } report)
                    _log.LogInformation("Audience retention of {Tenant}: {Verb} {Subscribers} closed readers and {Lines} consent log lines (older than {Cutoff:yyyy-MM-dd}).",
                        tenant.Id, report.DryRun ? "dry run, would delete" : "deleted", report.Subscribers, report.LogEntries, report.Cutoff);
            }
            catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                _log.LogWarning(e, "Audience retention of {Tenant} failed; it runs again in {Interval}.", tenant.Id, options.Value.SweepInterval);
            }
        }
    }
}
