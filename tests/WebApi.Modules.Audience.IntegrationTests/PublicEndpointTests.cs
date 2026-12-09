using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using soft.square.net.WebApi.Modules.Audience.Core.SubscriberAggregate;
using soft.square.net.WebApi.Modules.Audience.IntegrationTests.Data;
using soft.square.net.WebApi.Modules.Audience.UseCases.Subscribers;

namespace soft.square.net.WebApi.Modules.Audience.IntegrationTests;

public class PublicEndpointTests
{
    [Fact]
    public async Task Subscribe_then_confirm_grants_the_consents_and_logs_them()
    {
        await using var host = new AudienceHost();
        var response = await host.Subscribe("Reader@Example.com", adId: true);
        response.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        host.Mailer.Sent.Count.ShouldBe(1);
        host.Mailer.Sent[0].To.ShouldBe("reader@example.com");

        // Before the link is used nothing is granted.
        using (var db = host.NewContext())
        {
            var s = await db.Subscribers.Include(x => x.Consents).SingleAsync();
            s.Status.ShouldBe(SubscriberStatus.Pending);
            s.Consents.ShouldAllBe(c => c.GrantedAt == null);
            (await db.ConsentLog.CountAsync()).ShouldBe(0);
        }

        host.Clock.Advance(TimeSpan.FromMinutes(30));
        var confirm = await host.Http.GetAsync("/api/audience/public/confirm?token=" + host.LastConfirmToken());
        confirm.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await confirm.Content.ReadFromJsonAsync<Dictionary<string, System.Text.Json.JsonElement>>();
        body!["adId"].GetBoolean().ShouldBeTrue();
        body["newsletter"].GetBoolean().ShouldBeTrue();

        using var after = host.NewContext();
        var confirmed = await after.Subscribers.Include(x => x.Consents).SingleAsync();
        confirmed.Status.ShouldBe(SubscriberStatus.Confirmed);
        confirmed.Consents.ShouldAllBe(c => c.IsActive && c.GrantedAt == host.Clock.GetUtcNow());
        var log = await after.ConsentLog.ToListAsync();
        log.Count.ShouldBe(2);
        log.ShouldAllBe(e => e.Event == ConsentEvent.Granted && e.WordingVersion == soft.square.net.WebApi.Modules.Audience.Core.ConsentWording.Version && e.Source == "signup-form");
    }

    [Fact]
    public async Task Confirm_link_works_once()
    {
        await using var host = new AudienceHost();
        await host.Subscribe("a@example.com");
        var token = host.LastConfirmToken();
        (await host.Http.GetAsync("/api/audience/public/confirm?token=" + token)).StatusCode.ShouldBe(HttpStatusCode.OK);
        (await host.Http.GetAsync("/api/audience/public/confirm?token=" + token)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using var db = host.NewContext();
        (await db.ConsentLog.CountAsync()).ShouldBe(1); // the replay logged nothing
    }

    [Fact]
    public async Task Confirm_link_expires_after_48_hours()
    {
        await using var host = new AudienceHost();
        await host.Subscribe("a@example.com");
        var token = host.LastConfirmToken();
        host.Clock.Advance(TimeSpan.FromHours(48));
        var late = await host.Http.GetAsync("/api/audience/public/confirm?token=" + token);
        late.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await late.Content.ReadAsStringAsync()).ShouldContain("expired");
        using var db = host.NewContext();
        (await db.Subscribers.SingleAsync()).Status.ShouldBe(SubscriberStatus.Pending);
    }

    [Theory]
    [InlineData("")]
    [InlineData("garbage")]
    [InlineData("AAAA.BBBB")]
    public async Task Bad_tokens_are_400_on_every_public_endpoint(string token)
    {
        await using var host = new AudienceHost();
        (await host.Http.GetAsync("/api/audience/public/confirm?token=" + token)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await host.Http.PostAsync("/api/audience/public/unsubscribe?token=" + token, null)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await host.Http.PostAsync("/api/audience/public/withdraw-ad-id?token=" + token, null)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task A_manage_token_does_not_confirm_and_a_confirm_token_does_not_unsubscribe()
    {
        await using var host = new AudienceHost();
        await host.Subscribe("a@example.com");
        var confirmToken = host.LastConfirmToken();
        var manageToken = host.UnsubscribeTokenOf(host.Mailer.Sent[0]);
        (await host.Http.GetAsync("/api/audience/public/confirm?token=" + manageToken)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await host.Http.PostAsync("/api/audience/public/unsubscribe?token=" + confirmToken, null)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task The_answer_is_the_same_for_new_known_confirmed_and_throttled_addresses()
    {
        await using var host = new AudienceHost(o => o.ConfirmationCooldownMinutes = 5);
        var first = await host.Subscribe("a@example.com");
        var firstBody = await first.Content.ReadAsStringAsync();
        var repeat = await host.Subscribe("a@example.com");                     // cooldown
        host.Clock.Advance(TimeSpan.FromMinutes(10));
        await host.Http.GetAsync("/api/audience/public/confirm?token=" + host.LastConfirmToken());
        var confirmed = await host.Subscribe("a@example.com");                  // already confirmed
        var other = await host.Subscribe("b@example.com");

        foreach (var r in new[] { first, repeat, confirmed, other })
        {
            r.StatusCode.ShouldBe(HttpStatusCode.Accepted);
            (await r.Content.ReadAsStringAsync()).ShouldBe(firstBody);
        }
        host.Mailer.Sent.Count(m => m.To == "a@example.com").ShouldBe(1); // nothing re-sent to the known address
        host.Mailer.Sent.Count(m => m.To == "b@example.com").ShouldBe(1);
        firstBody.ShouldNotContain("a@example.com");
    }

    [Fact]
    public async Task Repeating_after_the_cooldown_sends_a_fresh_link_and_the_old_one_dies()
    {
        await using var host = new AudienceHost();
        await host.Subscribe("a@example.com");
        var old = host.LastConfirmToken();
        host.Clock.Advance(TimeSpan.FromMinutes(6));
        await host.Subscribe("a@example.com");
        host.Mailer.Sent.Count.ShouldBe(2);
        (await host.Http.GetAsync("/api/audience/public/confirm?token=" + old)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await host.Http.GetAsync("/api/audience/public/confirm?token=" + host.LastConfirmToken())).StatusCode.ShouldBe(HttpStatusCode.OK);
        using var db = host.NewContext();
        (await db.Subscribers.CountAsync()).ShouldBe(1);
    }

    [Fact]
    public async Task Per_email_limit_is_silent_per_client_limit_is_429()
    {
        await using var host = new AudienceHost(o => { o.SubscribeEmailPerHour = 2; o.SubscribeIpPerHour = 4; o.ConfirmationCooldownMinutes = 0; });
        for (var i = 0; i < 3; i++) (await host.Subscribe("a@example.com")).StatusCode.ShouldBe(HttpStatusCode.Accepted);
        host.Mailer.Sent.Count.ShouldBe(2); // the third looked the same, but nothing was sent
        (await host.Subscribe("b@example.com")).StatusCode.ShouldBe(HttpStatusCode.Accepted);
        (await host.Subscribe("c@example.com")).StatusCode.ShouldBe((HttpStatusCode)429); // fifth request from one client
    }

    [Theory]
    [InlineData("not-an-email", true, false)]
    [InlineData("a@example.com", false, false)]
    [InlineData("a@example.com", false, true)]
    public async Task Malformed_requests_are_400_and_store_nothing(string email, bool newsletter, bool adId)
    {
        await using var host = new AudienceHost();
        (await host.Subscribe(email, newsletter, adId)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        host.Mailer.Sent.ShouldBeEmpty();
        using var db = host.NewContext();
        (await db.Subscribers.CountAsync()).ShouldBe(0);
    }

    [Fact]
    public async Task No_key_means_503_and_nothing_stored()
    {
        await using var host = new AudienceHost(o => o.TokenKey = "");
        (await host.Subscribe("a@example.com")).StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        using var db = host.NewContext();
        (await db.Subscribers.CountAsync()).ShouldBe(0);
    }

    [Fact]
    public async Task A_failing_mailer_does_not_change_the_answer()
    {
        await using var host = new AudienceHost();
        host.Mailer.Fail = true;
        (await host.Subscribe("a@example.com")).StatusCode.ShouldBe(HttpStatusCode.Accepted);
    }

    [Fact]
    public async Task Unsubscribe_withdraws_everything_and_is_repeatable()
    {
        await using var host = new AudienceHost();
        await host.Subscribe("a@example.com", adId: true);
        var manage = host.UnsubscribeTokenOf(host.Mailer.Sent[0]);
        await host.Http.GetAsync("/api/audience/public/confirm?token=" + host.LastConfirmToken());

        (await host.Http.PostAsync("/api/audience/public/unsubscribe?token=" + manage, null)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await host.Http.PostAsync("/api/audience/public/unsubscribe?token=" + manage, null)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        using var db = host.NewContext();
        var s = await db.Subscribers.Include(x => x.Consents).SingleAsync();
        s.Status.ShouldBe(SubscriberStatus.Unsubscribed);
        s.Consents.ShouldAllBe(c => !c.IsActive);
        (await db.ConsentLog.CountAsync(e => e.Event == ConsentEvent.Withdrawn)).ShouldBe(2);
    }

    [Fact]
    public async Task Withdraw_ad_id_keeps_the_newsletter()
    {
        await using var host = new AudienceHost();
        await host.Subscribe("a@example.com", adId: true);
        var manage = host.UnsubscribeTokenOf(host.Mailer.Sent[0]);
        await host.Http.GetAsync("/api/audience/public/confirm?token=" + host.LastConfirmToken());

        (await host.Http.PostAsync("/api/audience/public/withdraw-ad-id?token=" + manage, null)).StatusCode.ShouldBe(HttpStatusCode.NoContent);

        using var db = host.NewContext();
        var s = await db.Subscribers.Include(x => x.Consents).SingleAsync();
        s.Status.ShouldBe(SubscriberStatus.Confirmed);
        s.HasActive(ConsentKind.Newsletter).ShouldBeTrue();
        s.HasActive(ConsentKind.AdId).ShouldBeFalse();
    }

    [Fact]
    public async Task Tokens_of_an_erased_subscriber_are_harmless()
    {
        await using var host = new AudienceHost();
        await host.Subscribe("a@example.com");
        var manage = host.UnsubscribeTokenOf(host.Mailer.Sent[0]);
        var confirm = host.LastConfirmToken();
        Guid id;
        using (var db = host.NewContext()) id = (await db.Subscribers.SingleAsync()).Id;
        (await host.Send(new EraseSubscriberCommand(id))).IsSuccess.ShouldBeTrue();

        (await host.Http.PostAsync("/api/audience/public/unsubscribe?token=" + manage, null)).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await host.Http.GetAsync("/api/audience/public/confirm?token=" + confirm)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Tokens_do_not_cross_tenants()
    {
        await using var host = new AudienceHost();
        await host.Subscribe("a@example.com");
        var token = host.LastConfirmToken();
        host.Tenant = "globex";
        (await host.Http.GetAsync("/api/audience/public/confirm?token=" + token)).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Admin_endpoints_need_a_signed_in_caller()
    {
        await using var host = new AudienceHost();
        foreach (var path in new[] { "/api/audience/subscribers", "/api/audience/subscribers/export", "/api/audience/consent-log", "/api/audience/counts" })
        {
            var r = await host.Http.GetAsync(path);
            ((int)r.StatusCode).ShouldBeOneOf(401, 403);
        }
        ((int)(await host.Http.DeleteAsync("/api/audience/subscribers/" + Guid.NewGuid())).StatusCode).ShouldBeOneOf(401, 403);
    }

    [Fact]
    public async Task Wording_endpoint_gives_both_texts_and_the_version()
    {
        await using var host = new AudienceHost();
        var en = await host.Http.GetFromJsonAsync<Dictionary<string, string>>("/api/audience/public/wording?lang=en");
        var ar = await host.Http.GetFromJsonAsync<Dictionary<string, string>>("/api/audience/public/wording");
        en!["version"].ShouldBe(soft.square.net.WebApi.Modules.Audience.Core.ConsentWording.Version);
        en["language"].ShouldBe("en");
        en["adId"].ShouldContain("never see my email or its hash");
        ar!["language"].ShouldBe("ar");
        ar["newsletter"].ShouldNotBe(en["newsletter"]);
    }

    [Fact]
    public async Task A_form_made_from_an_older_wording_is_refused_and_stores_nothing()
    {
        await using var host = new AudienceHost();
        var old = await host.Http.PostAsJsonAsync("/api/audience/public/subscribe",
            new { email = "a@example.com", language = "en", newsletter = true, adId = true, wordingVersion = "an-older-version" });
        old.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        host.Mailer.Sent.ShouldBeEmpty();
        var current = await host.Http.PostAsJsonAsync("/api/audience/public/subscribe",
            new { email = "a@example.com", language = "en", newsletter = true, adId = false, wordingVersion = soft.square.net.WebApi.Modules.Audience.Core.ConsentWording.Version });
        current.StatusCode.ShouldBe(HttpStatusCode.Accepted);
    }

    [Fact]
    public async Task The_client_ip_header_is_the_limit_key_only_when_configured()
    {
        await using var host = new AudienceHost(o => { o.ClientIpHeader = "X-Client-IP"; o.SubscribeIpPerHour = 1; });
        async Task<HttpStatusCode> Post(string ip)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, "/api/audience/public/subscribe")
            { Content = JsonContent.Create(new { email = ip + "@example.com", language = "en", newsletter = true, adId = false }) };
            request.Headers.Add("X-Client-IP", ip);
            return (await host.Http.SendAsync(request)).StatusCode;
        }
        (await Post("1.1.1.1")).ShouldBe(HttpStatusCode.Accepted);
        (await Post("1.1.1.1")).ShouldBe((HttpStatusCode)429);
        (await Post("2.2.2.2")).ShouldBe(HttpStatusCode.Accepted); // another reader behind the same front end
    }

    [Fact]
    public async Task Mail_links_carry_the_language()
    {
        await using var host = new AudienceHost(o => o.SiteBaseUrl = "https://news.example.com");
        await host.Subscribe("a@example.com", language: "en");
        host.Mailer.Sent[0].DevLink.ShouldStartWith("https://news.example.com/newsletter/confirm?token=");
        host.Mailer.Sent[0].DevLink.ShouldEndWith("&lang=en");
        host.Clock.Advance(TimeSpan.FromMinutes(10));
        await host.Subscribe("b@example.com", language: "fr");
        host.Mailer.Sent[1].DevLink.ShouldEndWith("&lang=ar");
    }
}
