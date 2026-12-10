using Microsoft.Extensions.Logging;
using soft.square.net.WebApi.Contracts.Mail;
using soft.square.net.WebApi.Modules.Audience.UseCases.Mail;

namespace soft.square.net.WebApi.Modules.Audience.UnitTests.UseCases;

/// <summary>The real sender: the mail goes through the host's ITransactionalMail, and its logs name the subscriber by id only.</summary>
public class PlatformMailerTests
{
    private sealed class Capture : ILoggerProvider, ILogger
    {
        public List<string> Lines { get; } = [];
        public ILogger CreateLogger(string categoryName) => this;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Lines.Add(formatter(state, exception));
        public void Dispose() { }
    }

    private readonly ITransactionalMail _host = Substitute.For<ITransactionalMail>();
    private readonly Capture _capture = new();

    private PlatformAudienceMailer Mailer() => new(_host, LoggerFactory.Create(b => b.AddProvider(_capture)));

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public async Task The_confirmation_goes_out_with_its_button_and_the_unsubscribe_note(string language)
    {
        var id = Guid.NewGuid();
        await Mailer().SendAsync(MailTemplates.Confirmation(id, "reader@example.com", language, "https://s/c?token=TOK", "https://s/u?token=UNS", true), default);

        var sent = _host.ReceivedCalls().Single().GetArguments()[0].ShouldBeOfType<TransactionalMail>();
        sent.ToAddress.ShouldBe("reader@example.com");
        sent.Kind.ShouldBe("audience.confirm");
        sent.Language.ShouldBe(language);
        sent.Content.ButtonUrl.ShouldBe("https://s/c?token=TOK");
        sent.Content.Notes!.Last().ShouldContain("https://s/u?token=UNS");
        sent.UnsubscribeUrl.ShouldBe("https://s/u?token=UNS"); // the List-Unsubscribe header
        new MailRequest(["x"], sent.Kind, new Dictionary<string, MailContent> { [language] = sent.Content }).Problem().ShouldBeNull();
    }

    [Fact]
    public async Task Nothing_but_the_subscriber_id_is_logged()
    {
        var id = Guid.NewGuid();
        await Mailer().SendAsync(MailTemplates.Confirmation(id, "secret.reader@example.com", "en", "https://s/c?token=TOK", "https://s/u?token=UNS", false), default);

        var all = string.Join(Environment.NewLine, _capture.Lines);
        all.ShouldContain(id.ToString());
        foreach (var secret in new[] { "secret.reader", "example.com", "TOK", "UNS", "newsletter" }) all.ShouldNotContain(secret, Case.Insensitive);
    }

    [Fact]
    public async Task A_refusal_by_the_host_reaches_the_caller_unchanged()
    {
        _host.SendAsync(Arg.Any<TransactionalMail>(), Arg.Any<CancellationToken>()).Returns(Task.FromException(new MailNotConfiguredException()));
        await Should.ThrowAsync<MailNotConfiguredException>(() =>
            Mailer().SendAsync(MailTemplates.Confirmation(Guid.NewGuid(), "r@example.com", "en", "https://s/c", "https://s/u", false), default));
    }
}
