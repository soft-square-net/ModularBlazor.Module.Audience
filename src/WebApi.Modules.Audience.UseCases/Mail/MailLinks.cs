using Microsoft.Extensions.Options;

namespace soft.square.net.WebApi.Modules.Audience.UseCases.Mail;

/// <summary>The links in the mails: the site's base address plus the page path with the token and the mail's language in it.</summary>
public sealed class MailLinks(IOptions<AudienceOptions> options)
{
    public string Confirm(string token, string language) => Build(options.Value.ConfirmPath, token, language);

    public string Unsubscribe(string token, string language) => Build(options.Value.UnsubscribePath, token, language);

    private string Build(string path, string token, string language)
    {
        var baseUrl = options.Value.SiteBaseUrl?.TrimEnd('/') ?? "";
        return baseUrl + path.Replace("{token}", token, StringComparison.Ordinal).Replace("{lang}", language == "en" ? "en" : "ar", StringComparison.Ordinal);
    }
}
