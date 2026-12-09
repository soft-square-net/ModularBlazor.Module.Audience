using System.Text;
using soft.square.net.WebApi.Modules.Audience.Core.SubscriberAggregate;
using soft.square.net.WebApi.Modules.Audience.Core.SubscriberAggregate.Specifications;

namespace soft.square.net.WebApi.Modules.Audience.UseCases.Subscribers;

/// <summary>The confirmed newsletter subscribers as CSV: one column, <c>email</c>, nothing else (no names, dates, consents or ids).</summary>
public sealed record ExportSubscribersQuery : IQuery<Result<string>>;

public sealed class ExportSubscribersHandler(IReadRepository<Subscriber> subscribers) : IQueryHandler<ExportSubscribersQuery, Result<string>>
{
    public async ValueTask<Result<string>> Handle(ExportSubscribersQuery query, CancellationToken ct)
    {
        var all = await subscribers.ListAsync(new NewsletterSubscribersSpec(), ct);
        var csv = new StringBuilder("email\r\n");
        foreach (var s in all) csv.Append(Cell(s.Email)).Append("\r\n");
        return csv.ToString();
    }

    /// <summary>An address starts with a letter or digit (checked at sign-up), so it is never read as a formula; commas and quotes are escaped anyway.</summary>
    internal static string Cell(string value) =>
        value.AsSpan().IndexOfAny(",\"\r\n") >= 0 ? "\"" + value.Replace("\"", "\"\"") + "\"" : value;
}
