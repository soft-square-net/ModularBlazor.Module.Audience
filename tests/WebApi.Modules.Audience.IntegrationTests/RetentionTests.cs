using Microsoft.EntityFrameworkCore;
using soft.square.net.WebApi.Modules.Audience.Core.SubscriberAggregate;
using soft.square.net.WebApi.Modules.Audience.IntegrationTests.Data;
using soft.square.net.WebApi.Modules.Audience.UseCases.Subscribers;

namespace soft.square.net.WebApi.Modules.Audience.IntegrationTests;

/// <summary>The consent-log retention rule: closed readers go after the period (default 24 months), everyone else stays.</summary>
public class RetentionTests
{
    private static AudienceHost NewHost(Action<soft.square.net.WebApi.Modules.Audience.UseCases.AudienceOptions>? more = null) =>
        new(o => { o.SubscribeIpPerHour = 100; o.SubscribeEmailPerHour = 100; more?.Invoke(o); });

    private static async Task Join(AudienceHost host, string email, bool adId = false)
    {
        await host.Subscribe(email, adId: adId);
        (await host.Http.GetAsync("/api/audience/public/confirm?token=" + host.LastConfirmToken())).EnsureSuccessStatusCode();
    }

    private static async Task Unsubscribe(AudienceHost host, int mailIndex) =>
        (await host.Http.PostAsync("/api/audience/public/unsubscribe?token=" + host.UnsubscribeTokenOf(host.Mailer.Sent[mailIndex]), null)).EnsureSuccessStatusCode();

    private static async Task<Guid> IdOf(AudienceHost host, string email)
    {
        using var db = host.NewContext();
        return (await db.Subscribers.SingleAsync(s => s.Email == email)).Id;
    }

    [Fact]
    public void The_default_is_24_months_and_the_job_really_deletes()
    {
        var o = new soft.square.net.WebApi.Modules.Audience.UseCases.AudienceOptions();
        o.ConsentRetentionMonths.ShouldBe(24);
        o.RetentionDryRun.ShouldBeFalse();
    }

    [Fact]
    public async Task A_reader_unsubscribed_more_than_the_period_ago_is_deleted_with_consents_and_log_and_an_active_one_never()
    {
        await using var host = NewHost();
        await Join(host, "gone@example.com", adId: true);   // mail 0
        await Join(host, "stays@example.com", adId: true);  // mail 1
        await Join(host, "recent@example.com");             // mail 2
        await Unsubscribe(host, 0);
        host.Clock.Advance(TimeSpan.FromDays(30 * 22));      // about 22 months on
        await Unsubscribe(host, 2);
        host.Clock.Advance(TimeSpan.FromDays(30 * 3));       // 25 months after the first, 3 after the second

        var report = (await host.Send(new PurgeExpiredCommand())).Value;
        report.DryRun.ShouldBeFalse();
        report.Subscribers.ShouldBe(1);
        report.LogEntries.ShouldBe(4); // 2 granted + 2 withdrawn (newsletter and ad ID) of the first reader

        using var db = host.NewContext();
        (await db.Subscribers.Select(s => s.Email).OrderBy(e => e).ToListAsync()).ShouldBe(["recent@example.com", "stays@example.com"]);
        (await db.Consents.CountAsync()).ShouldBeGreaterThan(0);
        var log = await db.ConsentLog.ToListAsync();
        log.Select(e => e.SubscriberId).Distinct().Count().ShouldBe(2); // only the two readers still held
    }

    [Fact]
    public async Task An_erased_reader_goes_after_the_period_counted_from_the_erase()
    {
        await using var host = NewHost();
        await Join(host, "erase-me@example.com", adId: true);
        var id = await IdOf(host, "erase-me@example.com");
        (await host.Send(new EraseSubscriberCommand(id))).IsSuccess.ShouldBeTrue();

        host.Clock.Advance(TimeSpan.FromDays(30 * 23));
        (await host.Send(new PurgeExpiredCommand())).Value.Subscribers.ShouldBe(0);
        host.Clock.Advance(TimeSpan.FromDays(30 * 2));
        (await host.Send(new PurgeExpiredCommand())).Value.Subscribers.ShouldBe(1);

        using var db = host.NewContext();
        (await db.Subscribers.CountAsync()).ShouldBe(0);
        (await db.ConsentLog.CountAsync()).ShouldBe(0);
        (await host.Send(new GetCountsQuery())).Value.Erased.ShouldBe(0);
    }

    [Fact]
    public async Task A_reader_who_signed_up_again_after_unsubscribing_is_not_closed()
    {
        await using var host = NewHost();
        await Join(host, "back@example.com");
        await Unsubscribe(host, 0);
        host.Clock.Advance(TimeSpan.FromDays(30 * 20));
        await Join(host, "back@example.com"); // a new confirmed consent
        host.Clock.Advance(TimeSpan.FromDays(30 * 20));

        (await host.Send(new PurgeExpiredCommand())).Value.Subscribers.ShouldBe(0);
        using var db = host.NewContext();
        (await db.Subscribers.CountAsync()).ShouldBe(1);
    }

    [Fact]
    public async Task The_dry_run_counts_and_deletes_nothing_whether_asked_by_the_setting_or_the_preview()
    {
        await using var host = NewHost(o => o.RetentionDryRun = true);
        await Join(host, "gone@example.com", adId: true);
        await Unsubscribe(host, 0);
        host.Clock.Advance(TimeSpan.FromDays(30 * 25));

        var job = (await host.Send(new PurgeExpiredCommand())).Value;
        job.DryRun.ShouldBeTrue();
        (job.Subscribers, job.LogEntries).ShouldBe((1, 4));
        var preview = (await host.Send(new RetentionPreviewQuery())).Value;
        (preview.Subscribers, preview.LogEntries, preview.DryRun).ShouldBe((1, 4, true));

        using var db = host.NewContext();
        (await db.Subscribers.CountAsync()).ShouldBe(1);
        (await db.ConsentLog.CountAsync()).ShouldBe(4);
    }

    [Fact]
    public async Task The_preview_is_a_dry_run_even_when_the_job_deletes()
    {
        await using var host = NewHost();
        await Join(host, "gone@example.com");
        await Unsubscribe(host, 0);
        host.Clock.Advance(TimeSpan.FromDays(30 * 25));

        (await host.Send(new RetentionPreviewQuery())).Value.Subscribers.ShouldBe(1);
        using (var db = host.NewContext()) (await db.Subscribers.CountAsync()).ShouldBe(1);
        (await host.Send(new PurgeExpiredCommand())).Value.Subscribers.ShouldBe(1);
        using var after = host.NewContext();
        (await after.Subscribers.CountAsync()).ShouldBe(0);
    }

    [Fact]
    public async Task A_period_of_zero_keeps_everything_forever()
    {
        await using var host = NewHost(o => o.ConsentRetentionMonths = 0);
        await Join(host, "old@example.com");
        await Unsubscribe(host, 0);
        host.Clock.Advance(TimeSpan.FromDays(365 * 30));

        var report = (await host.Send(new PurgeExpiredCommand())).Value;
        (report.Cutoff, report.Subscribers).ShouldBe((null, 0));
        using var db = host.NewContext();
        (await db.Subscribers.CountAsync()).ShouldBe(1);
    }

    [Fact]
    public async Task The_period_is_the_setting_not_a_constant()
    {
        await using var host = NewHost(o => o.ConsentRetentionMonths = 6);
        await Join(host, "short@example.com");
        await Unsubscribe(host, 0);
        host.Clock.Advance(TimeSpan.FromDays(30 * 7));
        (await host.Send(new PurgeExpiredCommand())).Value.Subscribers.ShouldBe(1);
    }
}
