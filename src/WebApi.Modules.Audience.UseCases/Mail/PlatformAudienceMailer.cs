using Microsoft.Extensions.Logging;
using soft.square.net.WebApi.Contracts.Mail;

namespace soft.square.net.WebApi.Modules.Audience.UseCases.Mail;

/// <summary>
/// Sends the module's mails through the host's <see cref="ITransactionalMail"/>: at once, from the deployment's sender under
/// the tenant's name, laid out like every platform mail. Nothing is queued or kept, and nothing is logged but the subscriber's
/// id: no address, subject or link. A failure (no mail server, a refused message) is thrown to the caller, which logs it by id
/// and keeps its answer the same; the reader can sign up again after the cooldown.
/// </summary>
public sealed class PlatformAudienceMailer(ITransactionalMail mail, ILoggerFactory loggers) : IAudienceMailer
{
    public const string Kind = "audience.confirm";
    private readonly ILogger _log = loggers.CreateLogger("soft.square.net.WebApi.Modules.Audience.Mail");

    public async Task SendAsync(AudienceMail message, CancellationToken ct)
    {
        var content = new MailContent(message.Subject, message.Paragraphs, message.ButtonText, message.ButtonUrl, message.Notes);
        await mail.SendAsync(new TransactionalMail(message.To, Kind, message.Language, content, message.UnsubscribeUrl), ct);
        _log.LogInformation("Confirmation mail sent for subscriber {SubscriberId}", message.SubscriberId);
    }
}
