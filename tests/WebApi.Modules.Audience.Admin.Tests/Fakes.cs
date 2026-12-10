using System.Net;
using System.Text;
using Microsoft.Extensions.Localization;
using soft.square.net.ModularBlazor.Abstractions.MudTail;
using soft.square.net.ModularBlazor.Abstractions.Shell;
using soft.square.net.Share.All.Localization;

namespace soft.square.net.WebApi.Modules.Audience.Admin.Tests;

/// <summary>What every component test registers: the module's texts through the platform's own localizer, a fake API.</summary>
public abstract class AudienceTestContext : BunitContext
{
    protected FakeApi Api { get; } = new();

    protected AudienceTestContext()
    {
        Services.AddSingleton<IStringLocalizerFactory>(new EmbeddedJsonStringLocalizerFactory());
        var factory = Substitute.For<IHttpClientFactory>();
        factory.CreateClient(Arg.Any<string>()).Returns(_ => new HttpClient(Api) { BaseAddress = new Uri("http://localhost/") });
        Services.AddSingleton(factory);
        Services.AddScoped<MudTailRuntime>();
        JSInterop.Mode = JSRuntimeMode.Loose;
        ComponentFactories.AddStub<PageHeader>();
    }

    protected static void InCulture(string culture, Action test)
    {
        var before = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo(culture);
            test();
        }
        finally
        {
            CultureInfo.CurrentUICulture = before;
        }
    }
}

/// <summary>The module's API answered from memory; every call is recorded. Erasing removes the reader from the next list.</summary>
public sealed class FakeApi : HttpMessageHandler
{
    private static readonly Guid Ada = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid Bob = Guid.Parse("22222222-2222-2222-2222-222222222222");

    public List<(string Method, string Path)> Calls { get; } = [];
    public HttpStatusCode EraseStatus { get; set; } = HttpStatusCode.NoContent;
    private readonly List<Guid> _erased = [];

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var path = request.RequestUri!.PathAndQuery;
        Calls.Add((request.Method.Method, path));
        if (path.StartsWith("/api/audience/counts"))
            return Json("""{"pending":2,"confirmed":5,"unsubscribed":1,"erased":3,"newsletterActive":4,"adIdActive":2}""");
        if (path.StartsWith("/api/audience/retention"))
            return Json("""{"cutoff":"2024-12-10T09:00:00Z","subscribers":3,"logEntries":9,"dryRun":true}""");
        if (path.StartsWith("/api/audience/subscribers/export")) return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("email\r\na@example.com\r\nb@example.com\r\n", Encoding.UTF8, "text/csv") });
        if (request.Method == HttpMethod.Delete)
        {
            _erased.Add(Guid.Parse(path.Split('?')[0].Split('/')[^1]));
            return Task.FromResult(new HttpResponseMessage(EraseStatus) { Content = new StringContent(EraseStatus == HttpStatusCode.NoContent ? "" : """{"status":403,"detail":"no"}""", Encoding.UTF8, "application/json") });
        }
        if (path.StartsWith("/api/audience/subscribers"))
        {
            var all = new[]
            {
                $$"""{"id":"{{Ada}}","email":"ada@example.com","status":"Confirmed","language":"ar","createdAt":"2026-12-01T10:00:00Z","confirmedAt":"2026-12-01T10:05:00Z","newsletterActive":true,"adIdActive":true}""",
                $$"""{"id":"{{Bob}}","email":"bob@example.com","status":"Pending","language":"en","createdAt":"2026-12-02T10:00:00Z","newsletterActive":false,"adIdActive":false}"""
            }.Where(r => !_erased.Any(e => r.Contains(e.ToString()))).ToArray();
            return Json($$"""{"items":[{{string.Join(",", all)}}],"page":1,"pageSize":25,"total":{{all.Length}}}""");
        }
        if (path.StartsWith("/api/audience/consent-log"))
            return Json($$"""{"items":[{"id":"{{Guid.NewGuid()}}","subscriberId":"{{Ada}}","kind":"AdId","event":"Granted","wordingVersion":"2026-12-draft-1","source":"confirm","at":"2026-12-01T10:05:00Z"}],"page":1,"pageSize":50,"total":1}""");
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
    }

    private static Task<HttpResponseMessage> Json(string body) =>
        Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
}
