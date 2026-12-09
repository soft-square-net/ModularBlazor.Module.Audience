using soft.square.net.WebApi.Modules.Audience.Core;
using soft.square.net.WebApi.Modules.Audience.Core.SubscriberAggregate;
using soft.square.net.WebApi.Modules.Audience.UseCases.Security;

namespace soft.square.net.WebApi.Modules.Audience.UseCases.Public;

/// <summary>The unsubscribe link of every mail: withdraws the newsletter and the ad-ID consent. Repeating it, or using it after an erase, succeeds.</summary>
public sealed record UnsubscribeCommand(string? Token) : ICommand<Result>;

/// <summary>Withdraws only the ad-ID (UID2) consent; the newsletter stays.</summary>
public sealed record WithdrawAdIdCommand(string? Token) : ICommand<Result>;

public sealed class UnsubscribeHandler(IRepository<Subscriber> subscribers, IAudienceStore store, AudienceTokens tokens, TimeProvider clock)
    : ICommandHandler<UnsubscribeCommand, Result>
{
    public ValueTask<Result> Handle(UnsubscribeCommand command, CancellationToken ct) =>
        WithdrawalHelper.RunAsync(subscribers, store, tokens, command.Token, (s, now) => s.Unsubscribe(now), clock, ct);
}

public sealed class WithdrawAdIdHandler(IRepository<Subscriber> subscribers, IAudienceStore store, AudienceTokens tokens, TimeProvider clock)
    : ICommandHandler<WithdrawAdIdCommand, Result>
{
    public ValueTask<Result> Handle(WithdrawAdIdCommand command, CancellationToken ct) =>
        WithdrawalHelper.RunAsync(subscribers, store, tokens, command.Token, (s, now) => s.WithdrawAdId(now), clock, ct);
}

internal static class WithdrawalHelper
{
    public static async ValueTask<Result> RunAsync(IRepository<Subscriber> subscribers, IAudienceStore store, AudienceTokens tokens, string? token,
        Func<Subscriber, DateTimeOffset, IReadOnlyList<ConsentLogEntry>> withdraw, TimeProvider clock, CancellationToken ct)
    {
        if (!tokens.IsConfigured) return Result.Unavailable("The newsletter is not set up on this site yet.");
        if (tokens.Verify(token, TokenPurpose.Manage).Claims is not { } claims)
            return Result.Invalid(new ValidationError("This link is not valid."));

        var subscriber = await subscribers.FirstOrDefaultAsync(new Core.SubscriberAggregate.Specifications.SubscriberByIdSpec(claims.SubscriberId), ct);
        if (subscriber is null) return Result.Success(); // erased or purged: nothing left to withdraw

        store.AddLog(withdraw(subscriber, clock.GetUtcNow()));
        await subscribers.UpdateAsync(subscriber, ct);
        return Result.Success();
    }
}
