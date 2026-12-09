using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace soft.square.net.WebApi.Modules.Audience.UseCases.Mail;

/// <summary>One mail to send: where, what, and which subscriber it is for (the id is what logs may say).</summary>
public sealed record AudienceMail(Guid SubscriberId, string To, string Subject, string TextBody, string HtmlBody, string? DevLink = null);

/// <summary>
/// Sends the module's mails. The real sender (the platform's mail module, or SMTP) is NOT built yet: only
/// <see cref="LoggingAudienceMailer"/> exists. Implementations must never log <see cref="AudienceMail.To"/>, the bodies
/// or the links; a subscriber is named by id.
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
