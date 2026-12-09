using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.WebAssembly.Authentication;
using Microsoft.Extensions.Localization;
using soft.square.net.ModularBlazor.Abstractions;
using soft.square.net.ModularBlazor.Abstractions.MudTail;
using soft.square.net.WebApi.Modules.Audience.Client;

namespace soft.square.net.WebApi.Modules.Audience.Admin;

/// <summary>
/// What every page of this module shares: the API client on the host's "WebApi" HttpClient (the gateway, with the access
/// token), one-call-at-a-time state, readable error messages and the module's texts (<see cref="L"/>).
/// </summary>
public abstract class AudiencePageBase : ComponentBase
{
    [Inject] protected IHttpClientFactory HttpClients { get; set; } = default!;
    [Inject] protected MudTailRuntime MudTail { get; set; } = default!;
    [Inject] protected IStringLocalizerFactory Texts { get; set; } = default!;

    private IStringLocalizer? _l;

    /// <summary>This module's texts (i18n/{culture}.json, keys are the English texts, so a missing translation shows English).</summary>
    protected IStringLocalizer L => _l ??= Texts.Create(GetType());

    protected AudienceClient Api => new(HttpClients.CreateClient(HttpClientNames.WebApi));

    protected bool Busy { get; private set; }
    protected string? Error { get; set; }

    /// <summary>Runs one API call: busy flag, error message and toast, and <paramref name="then"/> when it succeeded.</summary>
    protected async Task<bool> RunAsync(Func<Task> call, Func<Task>? then = null, bool toast = true)
    {
        Busy = true;
        Error = null;
        StateHasChanged();
        try
        {
            await call();
        }
        catch (AccessTokenNotAvailableException ex)
        {
            ex.Redirect();
            return false;
        }
        catch (Exception ex)
        {
            Error = Describe(ex);
            if (toast) await MudTail.ToastAsync(Error, "error");
            return false;
        }
        finally
        {
            Busy = false;
            StateHasChanged();
        }

        if (then is not null) await then();
        StateHasChanged();
        return true;
    }

    protected string Describe(Exception ex) => ex switch
    {
        AudienceApiException { StatusCode: 400 } => L["400: no tenant. The readers belong to a tenant: sign in to one (your organisation) to use them."],
        AudienceApiException { StatusCode: 401 } => L["401: the gateway did not accept the access token. Sign in again."],
        AudienceApiException { StatusCode: 403 } => L["403: your account lacks the permission for this (audience.read to look, audience.manage to erase) in this tenant."],
        AudienceApiException { StatusCode: 404 } => L["404: not found (already erased?)."],
        AudienceApiException api => $"{api.StatusCode}: {api.Message.Split('\n', 2)[0].Trim()}",
        HttpRequestException http => L["The gateway is not reachable ({0}).", http.Message],
        _ => ex.Message,
    };

    protected static string When(DateTimeOffset? at) => at?.ToLocalTime().ToString("yyyy-MM-dd HH:mm") ?? "";
}
