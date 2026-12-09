using soft.square.net.WebApi.Modules.Audience.UseCases.Mail;
using soft.square.net.WebApi.Modules.Audience.UseCases.Security;

namespace soft.square.net.WebApi.Modules.Audience.UnitTests.UseCases;

public class LimiterAndMailTests
{
    [Fact]
    public void Limiter_allows_up_to_the_limit_then_frees_after_the_window()
    {
        var clock = new TestClock();
        var limiter = new SlidingWindowLimiter(clock);
        var hour = TimeSpan.FromHours(1);
        for (var i = 0; i < 3; i++) limiter.TryAcquire("s", "k", 3, hour).ShouldBeTrue();
        limiter.TryAcquire("s", "k", 3, hour).ShouldBeFalse();
        limiter.TryAcquire("s", "other", 3, hour).ShouldBeTrue();
        limiter.TryAcquire("t", "k", 3, hour).ShouldBeTrue(); // scopes are separate
        clock.Advance(hour);
        limiter.TryAcquire("s", "k", 3, hour).ShouldBeTrue();
    }

    [Fact]
    public void A_limit_of_zero_refuses() => new SlidingWindowLimiter(new TestClock()).TryAcquire("s", "k", 0, TimeSpan.FromHours(1)).ShouldBeFalse();

    [Theory]
    [InlineData("en", "Unsubscribe")]
    [InlineData("ar", "إلغاء الاشتراك")]
    public void Confirmation_has_both_links_in_each_language(string lang, string footerWord)
    {
        var mail = MailTemplates.Confirmation(Guid.NewGuid(), "r@example.com", lang, "https://s/confirm?token=AAA", "https://s/unsub?token=BBB", adId: true);
        mail.TextBody.ShouldContain("https://s/confirm?token=AAA");
        mail.TextBody.ShouldContain("https://s/unsub?token=BBB");
        mail.ButtonUrl.ShouldBe("https://s/confirm?token=AAA");
        mail.Notes.Last().ShouldContain("https://s/unsub?token=BBB");
        mail.Language.ShouldBe(lang);
        mail.Notes.Last().ShouldContain(footerWord);
        mail.Subject.ShouldNotBeNullOrWhiteSpace();
        mail.TextBody.ShouldContain("UID2");
    }

    [Fact]
    public void Confirmation_without_ad_id_does_not_mention_it() =>
        MailTemplates.Confirmation(Guid.NewGuid(), "r@example.com", "en", "https://s/c", "https://s/u", false).TextBody.ShouldNotContain("UID2");

    [Fact]
    public void The_footer_carries_the_unsubscribe_link()
    {
        MailTemplates.FooterText("en", "https://s/u").ShouldContain("https://s/u");
        MailTemplates.FooterHtml("ar", "https://s/u?a=1&b=2").ShouldContain("https://s/u?a=1&amp;b=2");
    }
}
