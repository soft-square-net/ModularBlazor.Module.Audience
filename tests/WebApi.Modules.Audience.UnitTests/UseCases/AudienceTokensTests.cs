using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Modules.Audience.UseCases;
using soft.square.net.WebApi.Modules.Audience.UseCases.Security;

namespace soft.square.net.WebApi.Modules.Audience.UnitTests.UseCases;

public class AudienceTokensTests
{
    private const string Key = "unit-test-key-0123456789-abcdefghijklmnop";

    private sealed class TestTenant(string id) : ITenantContext
    {
        public TenantInfo? Tenant { get; } = new(id, id, TenantStatus.Active, [], "", "");
        public string? ResolvedBy => "test";
    }

    private static AudienceTokens Make(TestClock clock, string tenant = "acme", string key = Key) =>
        new(Options.Create(new AudienceOptions { TokenKey = key }), new TestTenant(tenant), clock);

    [Fact]
    public void Round_trips()
    {
        var clock = new TestClock();
        var t = Make(clock);
        var id = Guid.NewGuid();
        var token = t.Issue(TokenPurpose.Confirm, id, "nonce", clock.Now.AddHours(48));
        var check = t.Verify(token, TokenPurpose.Confirm);
        check.IsValid.ShouldBeTrue();
        check.Claims!.SubscriberId.ShouldBe(id);
        check.Claims.Nonce.ShouldBe("nonce");
    }

    [Fact]
    public void Tokens_are_url_safe() =>
        Make(new TestClock()).Issue(TokenPurpose.Manage, Guid.NewGuid(), "", null).ShouldMatch("^[A-Za-z0-9_.-]+$");

    [Fact]
    public void Expires()
    {
        var clock = new TestClock();
        var t = Make(clock);
        var token = t.Issue(TokenPurpose.Confirm, Guid.NewGuid(), "n", clock.Now.AddHours(48));
        clock.Advance(TimeSpan.FromHours(47));
        t.Verify(token, TokenPurpose.Confirm).IsValid.ShouldBeTrue();
        clock.Advance(TimeSpan.FromHours(1));
        t.Verify(token, TokenPurpose.Confirm).Error.ShouldBe(TokenError.Expired);
    }

    [Fact]
    public void A_manage_token_does_not_expire()
    {
        var clock = new TestClock();
        var t = Make(clock);
        var token = t.Issue(TokenPurpose.Manage, Guid.NewGuid(), "", null);
        clock.Advance(TimeSpan.FromDays(3650));
        t.Verify(token, TokenPurpose.Manage).IsValid.ShouldBeTrue();
    }

    [Fact]
    public void Purposes_do_not_mix()
    {
        var t = Make(new TestClock());
        var confirm = t.Issue(TokenPurpose.Confirm, Guid.NewGuid(), "n", DateTimeOffset.UtcNow.AddYears(1));
        var manage = t.Issue(TokenPurpose.Manage, Guid.NewGuid(), "", null);
        t.Verify(confirm, TokenPurpose.Manage).Error.ShouldBe(TokenError.WrongPurpose);
        t.Verify(manage, TokenPurpose.Confirm).Error.ShouldBe(TokenError.WrongPurpose);
    }

    [Fact]
    public void A_changed_payload_or_signature_fails()
    {
        var t = Make(new TestClock());
        var token = t.Issue(TokenPurpose.Manage, Guid.NewGuid(), "", null);
        var dot = token.IndexOf('.');
        var flipped = (token[0] == 'A' ? 'B' : 'A') + token[1..];
        t.Verify(flipped, TokenPurpose.Manage).IsValid.ShouldBeFalse();
        var badSig = token[..^2] + (token[^2] == 'A' ? "BB" : "AA");
        t.Verify(badSig, TokenPurpose.Manage).Error.ShouldBe(TokenError.BadSignature);
        t.Verify(token[..dot], TokenPurpose.Manage).Error.ShouldBe(TokenError.Malformed);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("garbage")]
    [InlineData("a.b.c")]
    [InlineData("!!!.???")]
    public void Garbage_is_malformed_or_bad(string? token) => Make(new TestClock()).Verify(token, TokenPurpose.Manage).IsValid.ShouldBeFalse();

    [Fact]
    public void Another_tenant_or_another_key_cannot_open_it()
    {
        var clock = new TestClock();
        var token = Make(clock, "acme").Issue(TokenPurpose.Manage, Guid.NewGuid(), "", null);
        Make(clock, "globex").Verify(token, TokenPurpose.Manage).Error.ShouldBe(TokenError.BadSignature);
        Make(clock, "acme", Key + "x").Verify(token, TokenPurpose.Manage).Error.ShouldBe(TokenError.BadSignature);
    }

    [Fact]
    public void A_short_or_missing_key_means_not_configured_and_nothing_is_signed()
    {
        var t = Make(new TestClock(), key: "short");
        t.IsConfigured.ShouldBeFalse();
        Should.Throw<InvalidOperationException>(() => t.Issue(TokenPurpose.Manage, Guid.NewGuid(), "", null));
        Make(new TestClock(), key: "").IsConfigured.ShouldBeFalse();
    }

    [Fact]
    public void Nonces_are_unique() => AudienceTokens.NewNonce().ShouldNotBe(AudienceTokens.NewNonce());
}
