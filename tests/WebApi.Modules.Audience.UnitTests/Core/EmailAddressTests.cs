using soft.square.net.WebApi.Modules.Audience.Core.SubscriberAggregate;

namespace soft.square.net.WebApi.Modules.Audience.UnitTests.Core;

public class EmailAddressTests
{
    [Theory]
    [InlineData("Reader@Example.COM", "reader@example.com")]
    [InlineData("  reader@example.com\t", "reader@example.com")]
    [InlineData("a.b+news@sub.example.org", "a.b+news@sub.example.org")]
    [InlineData("قارئ@مثال.كوم", "قارئ@مثال.كوم")]
    public void Normalizes(string input, string expected) => EmailAddress.Normalize(input).ShouldBe(expected);

    [Fact]
    public void Composed_and_decomposed_forms_are_one_address() =>
        EmailAddress.Normalize("café@example.com").ShouldBe(EmailAddress.Normalize("café@example.com"));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("no-at-sign")]
    [InlineData("two@@example.com")]
    [InlineData("a@b@example.com")]
    [InlineData("@example.com")]
    [InlineData("reader@")]
    [InlineData("reader@localhost")]
    [InlineData("reader@example..com")]
    [InlineData("reader@-example.com")]
    [InlineData("rea der@example.com")]
    [InlineData("=cmd|calc@example.com")]
    [InlineData("+1@example.com")]
    [InlineData("-x@example.com")]
    [InlineData("a..b@example.com")]
    public void Rejects(string? input) => EmailAddress.Normalize(input).ShouldBeNull();

    [Fact]
    public void Rejects_too_long() => EmailAddress.Normalize(new string('a', 60) + "@" + new string('b', 250) + ".com").ShouldBeNull();

    [Fact]
    public void Erased_placeholder_is_never_an_address() => EmailAddress.Normalize(EmailAddress.ErasedPlaceholder(Guid.NewGuid())).ShouldBeNull();
}
