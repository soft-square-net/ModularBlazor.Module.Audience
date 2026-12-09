using soft.square.net.WebApi.Modules.Audience.Core;
using soft.square.net.WebApi.Modules.Audience.Core.SubscriberAggregate;
using soft.square.net.WebApi.Modules.Audience.UseCases.Security;

namespace soft.square.net.WebApi.Modules.Audience.UseCases.Public;

/// <summary>The double opt-in: the link's token confirms the address and grants what was asked for, once.</summary>
public sealed record ConfirmCommand(string? Token) : ICommand<Result<Confirmed>>;

/// <summary>What the confirmed reader now has (the Site page shows it, and starts the UID2 step only when <see cref="AdId"/>).</summary>
public sealed record Confirmed(string Language, bool Newsletter, bool AdId, string WordingVersion);

public sealed class ConfirmHandler(IRepository<Subscriber> subscribers, IAudienceStore store, AudienceTokens tokens, TimeProvider clock)
    : ICommandHandler<ConfirmCommand, Result<Confirmed>>
{
    public const string InvalidMessage = "This link is not valid or was already used.";
    public const string ExpiredMessage = "This link has expired; please sign up again.";

    public async ValueTask<Result<Confirmed>> Handle(ConfirmCommand command, CancellationToken ct)
    {
        if (!tokens.IsConfigured) return Result<Confirmed>.Unavailable("The newsletter is not set up on this site yet.");
        var check = tokens.Verify(command.Token, TokenPurpose.Confirm);
        if (check.Claims is not { } claims)
            return check.Error == TokenError.Expired ? Result<Confirmed>.Invalid(new ValidationError(ExpiredMessage)) : Result<Confirmed>.Invalid(new ValidationError(InvalidMessage));

        // Unknown, erased or deleted: the same answer as a bad token.
        var subscriber = await subscribers.FirstOrDefaultAsync(new Core.SubscriberAggregate.Specifications.SubscriberByIdSpec(claims.SubscriberId), ct);
        if (subscriber is null) return Result<Confirmed>.Invalid(new ValidationError(InvalidMessage));

        switch (subscriber.Confirm(claims.Nonce, clock.GetUtcNow(), out var log))
        {
            case ConfirmOutcome.Expired: return Result<Confirmed>.Invalid(new ValidationError(ExpiredMessage));
            case ConfirmOutcome.Invalid: return Result<Confirmed>.Invalid(new ValidationError(InvalidMessage));
        }
        store.AddLog(log);
        await subscribers.UpdateAsync(subscriber, ct); // one save: the subscriber and its log rows
        return new Confirmed(subscriber.Language, subscriber.HasActive(ConsentKind.Newsletter), subscriber.HasActive(ConsentKind.AdId), ConsentWording.Version);
    }
}
