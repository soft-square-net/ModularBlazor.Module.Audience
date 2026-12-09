using soft.square.net.WebApi.Modules.Audience.Core;
using soft.square.net.WebApi.Modules.Audience.Core.SubscriberAggregate;

namespace soft.square.net.WebApi.Modules.Audience.UnitTests.Core;

public class SubscriberTests
{
    private static readonly DateTimeOffset Now = TestClock.Start;
    private static readonly DateTimeOffset Expiry = Now.AddHours(48);

    private static Subscriber New(bool newsletter = true, bool adId = false, string nonce = "n1") =>
        Subscriber.Register("Reader@Example.com", "en-GB", newsletter, adId, "signup-form", nonce, Expiry, Now);

    [Fact]
    public void Register_normalizes_and_grants_nothing()
    {
        var s = New(adId: true);
        s.Email.ShouldBe("reader@example.com");
        s.Language.ShouldBe("en");
        s.Status.ShouldBe(SubscriberStatus.Pending);
        s.HasActive(ConsentKind.Newsletter).ShouldBeFalse();
        s.HasActive(ConsentKind.AdId).ShouldBeFalse();
        s.HasPending(ConsentKind.Newsletter).ShouldBeTrue();
        s.HasPending(ConsentKind.AdId).ShouldBeTrue();
        s.Consents.ShouldAllBe(c => c.GrantedAt == null && c.WordingVersion == ConsentWording.Version);
    }

    [Fact]
    public void A_missing_ad_id_is_not_asked_for() => New(adId: false).HasPending(ConsentKind.AdId).ShouldBeFalse();

    [Fact]
    public void Unknown_language_is_arabic() =>
        Subscriber.Register("a@b.co", "fr", true, false, "x", "n", Expiry, Now).Language.ShouldBe("ar");

    [Fact]
    public void Ad_id_without_newsletter_is_refused() =>
        Should.Throw<DomainException>(() => New(newsletter: false, adId: true));

    [Fact]
    public void No_newsletter_is_refused() => Should.Throw<DomainException>(() => New(newsletter: false));

    [Fact]
    public void Bad_email_is_refused() =>
        Should.Throw<DomainException>(() => Subscriber.Register("nope", "ar", true, false, "x", "n", Expiry, Now));

    [Fact]
    public void Confirm_grants_what_was_asked_and_logs_it()
    {
        var s = New(adId: true);
        var later = Now.AddMinutes(10);
        s.Confirm("n1", later, out var log).ShouldBe(ConfirmOutcome.Confirmed);

        s.Status.ShouldBe(SubscriberStatus.Confirmed);
        s.ConfirmedAt.ShouldBe(later);
        s.HasActive(ConsentKind.Newsletter).ShouldBeTrue();
        s.HasActive(ConsentKind.AdId).ShouldBeTrue();
        log.Count.ShouldBe(2);
        log.ShouldAllBe(e => e.Event == ConsentEvent.Granted && e.At == later && e.WordingVersion == ConsentWording.Version && e.Source == "signup-form");
    }

    [Fact]
    public void Confirm_without_ad_id_leaves_it_ungranted()
    {
        var s = New(adId: false);
        s.Confirm("n1", Now, out _);
        s.HasActive(ConsentKind.Newsletter).ShouldBeTrue();
        s.HasActive(ConsentKind.AdId).ShouldBeFalse();
    }

    [Fact]
    public void A_confirmation_link_works_once()
    {
        var s = New();
        s.Confirm("n1", Now, out _).ShouldBe(ConfirmOutcome.Confirmed);
        s.Confirm("n1", Now.AddMinutes(1), out var log).ShouldBe(ConfirmOutcome.Invalid);
        log.ShouldBeEmpty();
    }

    [Fact]
    public void Wrong_nonce_is_invalid() => New().Confirm("other", Now, out _).ShouldBe(ConfirmOutcome.Invalid);

    [Fact]
    public void Confirm_after_expiry_is_expired_and_grants_nothing()
    {
        var s = New();
        s.Confirm("n1", Expiry, out var log).ShouldBe(ConfirmOutcome.Expired);
        log.ShouldBeEmpty();
        s.HasActive(ConsentKind.Newsletter).ShouldBeFalse();
        s.Status.ShouldBe(SubscriberStatus.Pending);
    }

    [Fact]
    public void A_new_request_replaces_the_older_link()
    {
        var s = New(nonce: "old");
        s.Request(true, false, "signup-form", "new", Expiry, Now.AddHours(1)).ShouldBeTrue();
        s.Confirm("old", Now.AddHours(2), out _).ShouldBe(ConfirmOutcome.Invalid);
        s.Confirm("new", Now.AddHours(2), out _).ShouldBe(ConfirmOutcome.Confirmed);
    }

    [Fact]
    public void Repeating_a_sign_up_that_is_in_force_sends_nothing()
    {
        var s = New();
        s.Confirm("n1", Now, out _);
        s.Request(true, false, "signup-form", "n2", Expiry, Now.AddDays(1)).ShouldBeFalse();
        s.ConfirmNonce.ShouldBeNull();
    }

    [Fact]
    public void A_confirmed_subscriber_can_add_the_ad_id_by_confirming_again()
    {
        var s = New();
        s.Confirm("n1", Now, out _);
        s.Request(true, true, "signup-form", "n2", Expiry, Now.AddDays(1)).ShouldBeTrue();
        s.HasActive(ConsentKind.AdId).ShouldBeFalse();
        s.Confirm("n2", Now.AddDays(1), out var log).ShouldBe(ConfirmOutcome.Confirmed);
        s.HasActive(ConsentKind.AdId).ShouldBeTrue();
        log.Select(e => e.Kind).ShouldBe([ConsentKind.AdId]);
    }

    [Fact]
    public void Unsubscribe_withdraws_everything_and_logs_it()
    {
        var s = New(adId: true);
        s.Confirm("n1", Now, out _);
        var log = s.Unsubscribe(Now.AddDays(1));

        s.Status.ShouldBe(SubscriberStatus.Unsubscribed);
        s.HasActive(ConsentKind.Newsletter).ShouldBeFalse();
        s.HasActive(ConsentKind.AdId).ShouldBeFalse();
        log.Select(e => e.Event).ShouldAllBe(e => e == ConsentEvent.Withdrawn);
        log.Count.ShouldBe(2);
        s.Unsubscribe(Now.AddDays(2)).ShouldBeEmpty(); // repeating changes nothing
    }

    [Fact]
    public void Unsubscribe_before_confirming_kills_the_pending_link()
    {
        var s = New();
        s.Unsubscribe(Now).ShouldBeEmpty(); // nothing was ever granted: nothing to log
        s.Confirm("n1", Now, out _).ShouldBe(ConfirmOutcome.Invalid);
        s.HasActive(ConsentKind.Newsletter).ShouldBeFalse();
    }

    [Fact]
    public void Withdraw_ad_id_keeps_the_newsletter()
    {
        var s = New(adId: true);
        s.Confirm("n1", Now, out _);
        var log = s.WithdrawAdId(Now.AddDays(1));
        s.HasActive(ConsentKind.AdId).ShouldBeFalse();
        s.HasActive(ConsentKind.Newsletter).ShouldBeTrue();
        s.Status.ShouldBe(SubscriberStatus.Confirmed);
        log.Single().Kind.ShouldBe(ConsentKind.AdId);
    }

    [Fact]
    public void Granting_again_after_a_withdrawal_is_a_new_record()
    {
        var s = New(adId: true);
        s.Confirm("n1", Now, out _);
        s.WithdrawAdId(Now.AddDays(1));
        s.Request(true, true, "signup-form", "n2", Now.AddDays(10), Now.AddDays(2));
        s.Confirm("n2", Now.AddDays(2), out _);
        s.Consents.Count(c => c.Kind == ConsentKind.AdId).ShouldBe(2);
        s.Consents.Count(c => c.Kind == ConsentKind.AdId && c.IsActive).ShouldBe(1);
    }

    [Fact]
    public void Resubscribing_after_unsubscribe_needs_a_new_confirmation()
    {
        var s = New();
        s.Confirm("n1", Now, out _);
        s.Unsubscribe(Now.AddDays(1));
        s.Request(true, false, "signup-form", "n2", Now.AddDays(10), Now.AddDays(2)).ShouldBeTrue();
        s.HasActive(ConsentKind.Newsletter).ShouldBeFalse();
        s.Confirm("n2", Now.AddDays(2), out _).ShouldBe(ConfirmOutcome.Confirmed);
        s.Status.ShouldBe(SubscriberStatus.Confirmed);
        s.UnsubscribedAt.ShouldBeNull();
    }

    [Fact]
    public void Cooldown_after_a_mail()
    {
        var s = New();
        s.MailedRecently(TimeSpan.FromMinutes(5), Now.AddMinutes(4)).ShouldBeTrue();
        s.MailedRecently(TimeSpan.FromMinutes(5), Now.AddMinutes(6)).ShouldBeFalse();
    }

    [Fact]
    public void Erase_removes_the_email_tokens_and_consents_and_keeps_a_log_row_without_email()
    {
        var s = New(adId: true);
        s.Confirm("n1", Now, out _);
        s.Request(true, true, "signup-form", "n2", Expiry, Now); // a link in flight, too
        var id = s.Id;

        var log = s.Erase(Now.AddDays(3));

        s.Status.ShouldBe(SubscriberStatus.Erased);
        s.Email.ShouldNotContain("@");
        s.Email.ShouldNotContain("reader");
        s.Language.ShouldBe("");
        s.Consents.ShouldBeEmpty();
        s.ConfirmNonce.ShouldBeNull();
        s.ConfirmExpiresAt.ShouldBeNull();
        s.ConfirmedAt.ShouldBeNull();
        log.Last().Event.ShouldBe(ConsentEvent.Erased);
        log.ShouldAllBe(e => e.SubscriberId == id);
        log.Count(e => e.Event == ConsentEvent.Withdrawn).ShouldBe(2);
    }

    [Fact]
    public void Erase_is_permanent_and_repeatable()
    {
        var s = New();
        s.Erase(Now);
        s.Erase(Now.AddDays(1)).ShouldBeEmpty();
        s.Confirm("n1", Now, out _).ShouldBe(ConfirmOutcome.Invalid);
        s.Request(true, true, "x", "n2", Expiry, Now).ShouldBeFalse();
        s.Unsubscribe(Now).ShouldBeEmpty();
        s.Status.ShouldBe(SubscriberStatus.Erased);
    }

    [Fact]
    public void Wording_has_a_version_and_both_languages()
    {
        ConsentWording.Version.ShouldNotBeNullOrWhiteSpace();
        foreach (var kind in ConsentKind.Kinds)
        {
            ConsentWording.Text(kind, "en").ShouldNotBe(ConsentWording.Text(kind, "ar"));
        }
        ConsentWording.Text(ConsentKind.AdId, "en").ShouldContain("never see my email or its hash");
    }
}
