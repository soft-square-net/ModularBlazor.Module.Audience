using Microsoft.Extensions.Options;

namespace soft.square.net.WebApi.Modules.Audience.UseCases.Mail;

/// <summary>The links in the mails: the site's base address plus the page path with the token in it.</summary>
public sealed class MailLinks(IOptions<AudienceOptions> options)
{
    public string Confirm(string token) => Build(options.Value.ConfirmPath, token);

    public string Unsubscribe(string token) => Build(options.Value.UnsubscribePath, token);

    private string Build(string path, string token)
    {
        var baseUrl = options.Value.SiteBaseUrl?.TrimEnd('/') ?? "";
        return baseUrl + path.Replace("{token}", token, StringComparison.Ordinal);
    }
}
