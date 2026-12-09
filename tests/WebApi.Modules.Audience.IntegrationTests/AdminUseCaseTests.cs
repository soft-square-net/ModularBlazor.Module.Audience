using Microsoft.EntityFrameworkCore;
using soft.square.net.WebApi.Modules.Audience.Core.SubscriberAggregate;
using soft.square.net.WebApi.Modules.Audience.IntegrationTests.Data;
using soft.square.net.WebApi.Modules.Audience.UseCases.Subscribers;

namespace soft.square.net.WebApi.Modules.Audience.IntegrationTests;

public class AdminUseCaseTests
{
    private static async Task Join(AudienceHost host, string email, bool adId = false, bool confirm = true)
    {
        await host.Subscribe(email, adId: adId);
        if (confirm) await host.Http.GetAsync("/api/audience/public/confirm?token=" + host.LastConfirmToken());
    }

    private static async Task<Guid> IdOf(AudienceHost host, string email)
    {
        using var db = host.NewContext();
        return (await db.Subscribers.SingleAsync(s => s.Email == email)).Id;
    }

    [Fact]
    public async Task List_pages_filters_and_searches()
    {
        await using var host = new AudienceHost(o => { o.SubscribeIpPerHour = 100; o.SubscribeEmailPerHour = 100; });
        await Join(host, "anna@example.com");
        host.Clock.Advance(TimeSpan.FromMinutes(1));
        await Join(host, "bob@example.org", confirm: false);
        host.Clock.Advance(TimeSpan.FromMinutes(1));
        await Join(host, "carl@example.com");

        var all = (await host.Send(new ListSubscribersQuery(PageSize: 2))).Value;
        all.Total.ShouldBe(3);
        all.Items.Select(i => i.Email).ShouldBe(["carl@example.com", "bob@example.org"]); // newest first
        (await host.Send(new ListSubscribersQuery(Page: 2, PageSize: 2))).Value.Items.Single().Email.ShouldBe("anna@example.com");
        (await host.Send(new ListSubscribersQuery(Status: "pending"))).Value.Items.Single().Email.ShouldBe("bob@example.org");
        (await host.Send(new ListSubscribersQuery(Search: "EXAMPLE.com"))).Value.Total.ShouldBe(2);
        (await host.Send(new ListSubscribersQuery(Search: "anna@example.com"))).Value.Items.Single().NewsletterActive.ShouldBeTrue();
        (await host.Send(new ListSubscribersQuery(Status: "nonsense"))).IsSuccess.ShouldBeFalse();
        (await host.Send(new ListSubscribersQuery(PageSize: 1000))).IsSuccess.ShouldBeFalse();
    }

    [Fact]
    public async Task Export_is_only_confirmed_newsletter_subscribers_and_only_emails()
    {
        await using var host = new AudienceHost(o => { o.SubscribeIpPerHour = 100; o.SubscribeEmailPerHour = 100; });
        await Join(host, "zed@example.com", adId: true);
        await Join(host, "amy@example.com");
        await Join(host, "pending@example.com", confirm: false);
        await Join(host, "gone@example.com");
        await Join(host, "erased@example.com");
        var unsub = host.UnsubscribeTokenOf(host.Mailer.Sent.Last(m => m.To == "gone@example.com"));
        await host.Http.PostAsync("/api/audience/public/unsubscribe?token=" + unsub, null);
        await host.Send(new EraseSubscriberCommand(await IdOf(host, "erased@example.com")));

        var csv = (await host.Send(new ExportSubscribersQuery())).Value;
        csv.ShouldBe("email\r\namy@example.com\r\nzed@example.com\r\n");
    }

    [Fact]
    public async Task Erase_keeps_nothing_personal_but_a_count_and_the_log()
    {
        await using var host = new AudienceHost();
        await Join(host, "reader@example.com", adId: true);
        var id = await IdOf(host, "reader@example.com");

        (await host.Send(new EraseSubscriberCommand(id))).IsSuccess.ShouldBeTrue();
        (await host.Send(new EraseSubscriberCommand(id))).IsSuccess.ShouldBeTrue(); // again: fine
        (await host.Send(new EraseSubscriberCommand(Guid.NewGuid()))).IsSuccess.ShouldBeFalse();

        using var db = host.NewContext();
        var row = await db.Subscribers.SingleAsync();
        row.Status.ShouldBe(SubscriberStatus.Erased);
        row.Email.ShouldNotContain("@");
        (await db.Consents.CountAsync()).ShouldBe(0);
        var log = await db.ConsentLog.OrderBy(e => e.At).ToListAsync();
        log.Count(e => e.Event == ConsentEvent.Granted).ShouldBe(2);   // the proof of what was agreed stays
        log.Count(e => e.Event == ConsentEvent.Erased).ShouldBe(1);
        // Nothing in any column of the database holds the address.
        (await db.Subscribers.Select(s => s.Email).ToListAsync()).ShouldAllBe(e => !e.Contains("reader") && !e.Contains("example"));
        (await db.ConsentLog.Select(e => e.Source + e.Kind + e.WordingVersion).ToListAsync()).ShouldAllBe(e => !e.Contains("reader"));

        (await host.Send(new GetCountsQuery())).Value.Erased.ShouldBe(1);
        (await host.Send(new ListSubscribersQuery())).Value.Total.ShouldBe(0);
        // The old reader can sign up again: a new, separate subscriber.
        host.Clock.Advance(TimeSpan.FromMinutes(10));
        await host.Subscribe("reader@example.com");
        using var again = host.NewContext();
        (await again.Subscribers.CountAsync()).ShouldBe(2);
    }

    [Fact]
    public async Task Consent_log_filters_and_pages()
    {
        await using var host = new AudienceHost();
        await Join(host, "a@example.com", adId: true);
        var id = await IdOf(host, "a@example.com");
        var unsub = host.UnsubscribeTokenOf(host.Mailer.Sent[0]);
        host.Clock.Advance(TimeSpan.FromHours(1));
        await host.Http.PostAsync("/api/audience/public/withdraw-ad-id?token=" + unsub, null);

        var all = (await host.Send(new ListConsentLogQuery(id))).Value;
        all.Total.ShouldBe(3);
        all.Items[0].Event.ShouldBe("withdrawn");
        all.Items[0].Kind.ShouldBe("ad-id");
        (await host.Send(new ListConsentLogQuery(null, "newsletter"))).Value.Total.ShouldBe(1);
        (await host.Send(new ListConsentLogQuery(Guid.NewGuid()))).Value.Total.ShouldBe(0);
        (await host.Send(new ListConsentLogQuery(PageSize: 2))).Value.Items.Count.ShouldBe(2);
    }

    [Fact]
    public async Task Counts()
    {
        await using var host = new AudienceHost(o => { o.SubscribeIpPerHour = 100; o.SubscribeEmailPerHour = 100; });
        await Join(host, "a@example.com", adId: true);
        await Join(host, "b@example.com");
        await Join(host, "c@example.com", confirm: false);
        var unsub = host.UnsubscribeTokenOf(host.Mailer.Sent.Last(m => m.To == "b@example.com"));
        await host.Http.PostAsync("/api/audience/public/unsubscribe?token=" + unsub, null);

        var counts = (await host.Send(new GetCountsQuery())).Value;
        counts.Pending.ShouldBe(1);
        counts.Confirmed.ShouldBe(1);
        counts.Unsubscribed.ShouldBe(1);
        counts.Erased.ShouldBe(0);
        counts.NewsletterActive.ShouldBe(1);
        counts.AdIdActive.ShouldBe(1);
    }

    [Fact]
    public async Task Retention_deletes_unconfirmed_after_7_days_and_nothing_else()
    {
        await using var host = new AudienceHost(o => { o.SubscribeIpPerHour = 100; o.SubscribeEmailPerHour = 100; });
        await Join(host, "old-pending@example.com", confirm: false);
        await Join(host, "confirmed@example.com");
        host.Clock.Advance(TimeSpan.FromDays(6));
        await Join(host, "new-pending@example.com", confirm: false);

        (await host.Send(new PurgeUnconfirmedCommand())).Value.ShouldBe(0); // nobody is 7 days old yet
        host.Clock.Advance(TimeSpan.FromDays(1.5));
        (await host.Send(new PurgeUnconfirmedCommand())).Value.ShouldBe(1);

        using var db = host.NewContext();
        (await db.Subscribers.Select(s => s.Email).OrderBy(e => e).ToListAsync()).ShouldBe(["confirmed@example.com", "new-pending@example.com"]);
        (await db.Consents.CountAsync()).ShouldBe(2); // the purged one's pending records went with it (cascade)
    }

    [Fact]
    public async Task One_tenant_never_sees_or_collides_with_another()
    {
        await using var host = new AudienceHost();
        await Join(host, "same@example.com");
        host.Tenant = "globex";
        await Join(host, "same@example.com");
        (await host.Send(new ListSubscribersQuery())).Value.Total.ShouldBe(1);
        host.Tenant = "acme";
        (await host.Send(new ListSubscribersQuery())).Value.Total.ShouldBe(1);
        using var db = host.NewContext();
        (await db.Subscribers.IgnoreQueryFilters().CountAsync()).ShouldBe(2);
    }

    [Fact]
    public async Task The_database_refuses_a_second_row_for_the_same_email_in_a_tenant()
    {
        await using var host = new AudienceHost();
        using var db = host.NewContext();
        var now = DateTimeOffset.UtcNow;
        db.Subscribers.Add(Subscriber.Register("dup@example.com", "ar", true, false, "x", "n", now.AddHours(1), now));
        db.SaveChanges();
        db.Subscribers.Add(Subscriber.Register("dup@example.com", "ar", true, false, "x", "n", now.AddHours(1), now));
        Should.Throw<DbUpdateException>(() => db.SaveChanges());
    }
}
