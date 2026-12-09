using Microsoft.Extensions.Logging;
using soft.square.net.WebApi.Modules.Audience.Core;
using soft.square.net.WebApi.Modules.Audience.Core.SubscriberAggregate;
using soft.square.net.WebApi.Modules.Audience.Core.SubscriberAggregate.Specifications;

namespace soft.square.net.WebApi.Modules.Audience.UseCases.Subscribers;

/// <summary>
/// Erases a subscriber for good (the reader's deletion right): the email, the language, the tokens and the consent
/// records go; an anonymous row (counted as erased) and the consent log, which holds no email, stay. Erasing twice is fine.
/// </summary>
public sealed record EraseSubscriberCommand(Guid Id) : ICommand<Result>;

public sealed class EraseSubscriberHandler(IRepository<Subscriber> subscribers, IAudienceStore store, TimeProvider clock, ILoggerFactory loggers)
    : ICommandHandler<EraseSubscriberCommand, Result>
{
    private readonly ILogger _log = loggers.CreateLogger("soft.square.net.WebApi.Modules.Audience.Erase");

    public async ValueTask<Result> Handle(EraseSubscriberCommand command, CancellationToken ct)
    {
        var subscriber = await subscribers.FirstOrDefaultAsync(new SubscriberByIdSpec(command.Id), ct);
        if (subscriber is null) return Result.NotFound($"Subscriber {command.Id} was not found.");

        var log = subscriber.Erase(clock.GetUtcNow());
        store.AddLog(log);
        await subscribers.UpdateAsync(subscriber, ct);
        if (log.Count > 0) _log.LogInformation("Subscriber {SubscriberId} was erased.", command.Id);
        return Result.Success();
    }
}
