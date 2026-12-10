using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace soft.square.net.WebApi.Modules.Audience.UseCases.Mail;

/// <summary>
/// One mail to send: where, what (plain text, laid out by the platform's mail layout), and which subscriber it is for (the id
/// is what logs may say). The button is the confirmation link; the notes carry the unsubscribe link.
/// </summary>
public sealed record AudienceMail(Guid SubscriberId, string To, string Language, string Subject, IReadOnlyList<string> Paragraphs,
    string ButtonText, string ButtonUrl, IReadOnlyList<string> Notes, string? UnsubscribeUrl = null)
{
    /// <summary>The link a developer clicks (the fake mailer logs it when <c>Audience:LogMailLinks</c> is on).</summary>
    public string DevLink => ButtonUrl;

    /// <summary>The whole text, for tests and the logging fake.</summary>
    public string TextBody => string.Join("\n", Paragraphs.Append(ButtonUrl).Concat(Notes));
}

/// <summary>
/// Sends the module's mails: <see cref="PlatformAudienceMailer"/> through the host's <c>ITransactionalMail</c>, or
/// <see cref="LoggingAudienceMailer"/> where the host has none. Implementations must never log <see cref="AudienceMail.To"/>, the
/// bodies or the links; a subscriber is named by id.
/// </summary>
public interface IAudienceMailer
{
    Task SendAsync(AudienceMail mail, CancellationToken ct);
}

/// <summary>
/// The development fake: logs that a mail would go out (subscriber id and subject only, never the address) and sends
/// nothing. With <c>Audience:LogMailLinks</c> on, it also logs the link, so a developer can click through the double
/// opt-in; the link holds a token, so that switch stays off outside development.
/// </summary>
public sealed class LoggingAudienceMailer(ILoggerFactory loggers, IOptions<AudienceOptions> options) : IAudienceMailer
{
    private readonly ILogger _log = loggers.CreateLogger("soft.square.net.WebApi.Modules.Audience.Mail");

    public Task SendAsync(AudienceMail mail, CancellationToken ct)
    {
        if (options.Value.LogMailLinks && mail.DevLink is { } link)
            _log.LogInformation("FAKE MAIL for subscriber {SubscriberId}: {Subject}; link {Link}", mail.SubscriberId, mail.Subject, link);
        else
            _log.LogInformation("FAKE MAIL for subscriber {SubscriberId}: {Subject} (nothing was sent)", mail.SubscriberId, mail.Subject);
        return Task.CompletedTask;
    }
}
