using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Modules.Audience.UseCases;
using soft.square.net.WebApi.Modules.Audience.UseCases.Mail;

namespace soft.square.net.WebApi.Modules.Audience.UnitTests.UseCases;

public class MailerLoggingTests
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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_fake_mailer_never_logs_the_address_or_the_body(bool logLinks)
    {
        var capture = new Capture();
        var mailer = new LoggingAudienceMailer(LoggerFactory.Create(b => b.AddProvider(capture)), Options.Create(new AudienceOptions { LogMailLinks = logLinks }));
        var id = Guid.NewGuid();
        await mailer.SendAsync(MailTemplates.Confirmation(id, "secret.reader@example.com", "en", "https://s/c?token=TOK", "https://s/u?token=UNS", true), default);

        var all = string.Join("\n", capture.Lines);
        all.ShouldContain(id.ToString());
        all.ShouldNotContain("secret.reader");
        all.ShouldNotContain("example.com");
        all.ShouldNotContain("UNS");
        if (logLinks) all.ShouldContain("TOK"); else all.ShouldNotContain("TOK");
    }
}
