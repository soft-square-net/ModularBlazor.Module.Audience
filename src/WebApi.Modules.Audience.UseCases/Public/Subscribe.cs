using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Modules.Audience.Core;
using soft.square.net.WebApi.Modules.Audience.Core.SubscriberAggregate;
using soft.square.net.WebApi.Modules.Audience.Core.SubscriberAggregate.Specifications;
using soft.square.net.WebApi.Modules.Audience.UseCases.Mail;
using soft.square.net.WebApi.Modules.Audience.UseCases.Security;

namespace soft.square.net.WebApi.Modules.Audience.UseCases.Public;

/// <summary>The consent source recorded for a sign-up through the public endpoint.</summary>
public static class ConsentSources
{
    public const string SignupForm = "signup-form";
}

/// <summary>
/// A reader asks for the newsletter, and, only with it, for the ad-ID (UID2) consent. Always succeeds the same way
/// whether the address is new, known, confirmed, unsubscribed or throttled: the answer never tells. Only a malformed
/// request (bad address, no newsletter, ad ID without newsletter) is refused, which tells nothing about the address.
/// </summary>
public sealed record SubscribeCommand(string? Email, string? Language, bool Newsletter, bool AdId, string? WordingVersion = null) : ICommand<Result>;

public sealed class SubscribeHandler(IRepository<Subscriber> subscribers, AudienceTokens tokens, MailLinks links, IAudienceMailer mailer,
    SlidingWindowLimiter limiter, IOptions<AudienceOptions> options, TimeProvider clock, ILoggerFactory loggers)
    : ICommandHandler<SubscribeCommand, Result>
{
    private readonly ILogger _log = loggers.CreateLogger("soft.square.net.WebApi.Modules.Audience.Subscribe");

    public async ValueTask<Result> Handle(SubscribeCommand command, CancellationToken ct)
    {
        if (!tokens.IsConfigured) return Result.Unavailable("The newsletter is not set up on this site yet.");
        if (EmailAddress.Normalize(command.Email) is not { } email)
            return Result.Invalid(new ValidationError(nameof(command.Email), "The email address is not valid."));
        if (!command.Newsletter)
            return Result.Invalid(new ValidationError(nameof(command.Newsletter), "Choose the newsletter to sign up."));
        if (command.AdId && !command.Newsletter)
            return Result.Invalid(new ValidationError(nameof(command.AdId), "The ad-ID consent can only be given together with the newsletter."));

        // The form was made from an older wording than the one in force: the reader did not see these texts.
        if (command.WordingVersion is { } shown && shown != ConsentWording.Version)
            return Result.Conflict("The consent wording changed; reload the form and read it again.");

        var o = options.Value;
        // Over the per-email limit: the same answer, and nothing is sent.
        if (!limiter.TryAcquire("subscribe-email", email, o.SubscribeEmailPerHour, TimeSpan.FromHours(1))) return Result.Success();

        var now = clock.GetUtcNow();
        var nonce = AudienceTokens.NewNonce();
        var expires = now.AddHours(o.ConfirmationHours);
        var existing = await subscribers.FirstOrDefaultAsync(new SubscriberByEmailSpec(email), ct);

        Subscriber subscriber;
        if (existing is null)
        {
            subscriber = Subscriber.Register(email, command.Language, command.Newsletter, command.AdId, ConsentSources.SignupForm, nonce, expires, now);
            try { await subscribers.AddAsync(subscriber, ct); }
            catch (Exception e) when (e.GetType().Name == "DbUpdateException")
            {
                // Two sign-ups of one address at once: the unique index let one in. Treat the other as a repeat.
                _log.LogDebug(e, "A sign-up lost the race for a new address.");
                return Result.Success();
            }
        }
        else
        {
            if (existing.MailedRecently(TimeSpan.FromMinutes(o.ConfirmationCooldownMinutes), now)) return Result.Success();
            if (!existing.Request(command.Newsletter, command.AdId, ConsentSources.SignupForm, nonce, expires, now)) return Result.Success();
            await subscribers.UpdateAsync(existing, ct);
            subscriber = existing;
        }

        await SendConfirmationAsync(subscriber, nonce, expires, command.AdId, ct);
        return Result.Success();
    }

    private async Task SendConfirmationAsync(Subscriber subscriber, string nonce, DateTimeOffset expires, bool adId, CancellationToken ct)
    {
        var confirm = links.Confirm(tokens.Issue(TokenPurpose.Confirm, subscriber.Id, nonce, expires), subscriber.Language);
        var unsubscribe = links.Unsubscribe(tokens.Issue(TokenPurpose.Manage, subscriber.Id, "", null), subscriber.Language);
        try
        {
            await mailer.SendAsync(MailTemplates.Confirmation(subscriber.Id, subscriber.Email, subscriber.Language, confirm, unsubscribe, adId), ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // The answer stays the same; the reader can sign up again after the cooldown. Id only, never the address.
            _log.LogWarning(e, "The confirmation mail for subscriber {SubscriberId} could not be sent.", subscriber.Id);
        }
    }
}
