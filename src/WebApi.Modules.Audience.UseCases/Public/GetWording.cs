using soft.square.net.WebApi.Modules.Audience.Core;
using soft.square.net.WebApi.Modules.Audience.Core.SubscriberAggregate;

namespace soft.square.net.WebApi.Modules.Audience.UseCases.Public;

/// <summary>The consent texts in force for a sign-up form, in one language, and their version (DRAFT wording: see <c>ConsentWording</c>).</summary>
public sealed record GetWordingQuery(string? Language) : IQuery<Result<WordingDto>>;

public sealed record WordingDto(string Version, string Language, string Newsletter, string AdId);

public sealed class GetWordingHandler : IQueryHandler<GetWordingQuery, Result<WordingDto>>
{
    public ValueTask<Result<WordingDto>> Handle(GetWordingQuery query, CancellationToken ct)
    {
        var language = Subscriber.NormalizeLanguage(query.Language);
        return ValueTask.FromResult(Result<WordingDto>.Success(new WordingDto(ConsentWording.Version, language,
            ConsentWording.Text(ConsentKind.Newsletter, language), ConsentWording.Text(ConsentKind.AdId, language))));
    }
}
