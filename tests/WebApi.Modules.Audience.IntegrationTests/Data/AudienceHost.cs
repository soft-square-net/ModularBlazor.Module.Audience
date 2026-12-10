using System.Net.Http.Json;
using Carter;
using Mediator;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Tenancy;
using soft.square.net.WebApi.Data;
using soft.square.net.WebApi.Modules.Audience.Core;
using soft.square.net.WebApi.Modules.Audience.Core.SubscriberAggregate;
using soft.square.net.WebApi.Modules.Audience.Infrastructure.Data;
using soft.square.net.WebApi.Modules.Audience.UseCases;
using soft.square.net.WebApi.Modules.Audience.UseCases.Mail;
using soft.square.net.WebApi.Modules.Audience.UseCases.Security;
using soft.square.net.WebApi.Modules.Audience.Web;
using soft.square.net.WebApi.Modules.Audience.Web.Configurations;

namespace soft.square.net.WebApi.Modules.Audience.IntegrationTests.Data;

/// <summary>A clock a test moves.</summary>
public sealed class MovableClock(DateTimeOffset start) : TimeProvider
{
    private DateTimeOffset _now = start;
    public override DateTimeOffset GetUtcNow() => _now;
    public void Advance(TimeSpan by) => _now += by;
}

/// <summary>Records the mails instead of sending them; a test reads the link out of the last one.</summary>
public sealed class CapturingMailer : IAudienceMailer
{
    public List<AudienceMail> Sent { get; } = [];
    public bool Fail { get; set; }

    public Task SendAsync(AudienceMail mail, CancellationToken ct)
    {
        if (Fail) throw new InvalidOperationException("mail down");
        Sent.Add(mail);
        return Task.CompletedTask;
    }
}

/// <summary>
/// The module's real route table, mediator and handlers in an in-process server over one in-memory SQLite database,
/// for one tenant ("acme") unless <see cref="Tenant"/> says otherwise. The platform's tenant resolution, auth and
/// permission grants are not part of it (the admin endpoints are tested through their use cases).
/// </summary>
public sealed class AudienceHost : IAsyncDisposable
{
    public const string Key = "integration-test-key-0123456789abcdefghij";
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly WebApplication _app;

    public MovableClock Clock { get; } = new(new DateTimeOffset(2026, 12, 9, 9, 0, 0, TimeSpan.Zero));
    public CapturingMailer Mailer { get; } = new();
    public string Tenant { get; set; } = "acme";
    public HttpClient Http { get; }

    public AudienceHost(Action<AudienceOptions>? configure = null)
    {
        _connection.Open();
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        var s = builder.Services;
        s.AddRouting();
        s.AddLogging();
        s.AddAuthentication("none").AddScheme<AuthenticationSchemeOptions, NobodyHandler>("none", _ => { });
        s.AddAuthorization();
        s.AddSingleton<TimeProvider>(Clock);
        s.AddSingleton(Mailer);
        s.AddSingleton<IAudienceMailer>(Mailer);
        s.AddSingleton<SlidingWindowLimiter>();
        s.Configure<AudienceOptions>(o => { o.TokenKey = Key; configure?.Invoke(o); });
        s.AddScoped<ITenantContext>(_ => new TestTenant(Tenant));
        s.AddDbContext<AudienceDbContext>(o => o.UseSqlite(_connection).ReplaceService<IModelCustomizer, SqliteDateTimeOffsetCustomizer>());
        s.AddScoped<IRepository<Subscriber>, EfRepository<AudienceDbContext, Subscriber>>();
        s.AddScoped<IReadRepository<Subscriber>, EfRepository<AudienceDbContext, Subscriber>>();
        s.AddScoped<IRepository<ConsentLogEntry>, EfRepository<AudienceDbContext, ConsentLogEntry>>();
        s.AddScoped<IReadRepository<ConsentLogEntry>, EfRepository<AudienceDbContext, ConsentLogEntry>>();
        s.AddScoped<IAudienceStore, AudienceStore>();
        s.AddScoped<AudienceTokens>();
        s.AddScoped<MailLinks>();
        s.AddScoped<soft.square.net.WebApi.Modules.Audience.UseCases.Subscribers.RetentionPurger>();
        s.AddMediatorSourceGen();

        _app = builder.Build();
        using (var scope = _app.Services.CreateScope())
            scope.ServiceProvider.GetRequiredService<AudienceDbContext>().Database.EnsureCreated();
        _app.UseAuthentication();
        _app.UseAuthorization();
        new AudienceRoutes().AddRoutes(_app.MapGroup("/api/audience"));
        _app.StartAsync().GetAwaiter().GetResult();
        Http = _app.GetTestClient();
    }

    /// <summary>Runs something in a fresh request scope (a new DbContext, as a new request gets).</summary>
    public async Task<T> InScope<T>(Func<IServiceProvider, Task<T>> work)
    {
        await using var scope = _app.Services.CreateAsyncScope();
        return await work(scope.ServiceProvider);
    }

    public Task<T> Send<T>(ICommand<T> request) => InScope(sp => sp.GetRequiredService<ISender>().Send(request).AsTask());

    public Task<T> Send<T>(IQuery<T> request) => InScope(sp => sp.GetRequiredService<ISender>().Send(request).AsTask());

    public Task<HttpResponseMessage> Subscribe(string email, bool newsletter = true, bool adId = false, string language = "en") =>
        Http.PostAsJsonAsync("/api/audience/public/subscribe", new { email, language, newsletter, adId });

    /// <summary>The token of the last confirmation mail's link.</summary>
    public string LastConfirmToken() => TokenOf(Mailer.Sent.Last().DevLink!);

    public string UnsubscribeTokenOf(AudienceMail mail)
    {
        // The unsubscribe link is the last URL of the text body.
        var url = mail.TextBody.Split(' ', '\n').Last(w => w.Contains("unsubscribe"));
        return TokenOf(url);
    }

    public static string TokenOf(string url)
    {
        var token = url[(url.IndexOf("token=", StringComparison.Ordinal) + 6)..];
        return token.Contains('&') ? token[..token.IndexOf('&')] : token;
    }

    public AudienceDbContext NewContext(string tenant = "acme") =>
        new(new DbContextOptionsBuilder<AudienceDbContext>().UseSqlite(_connection).ReplaceService<IModelCustomizer, SqliteDateTimeOffsetCustomizer>().Options, new TestTenant(tenant));

    public async ValueTask DisposeAsync()
    {
        Http.Dispose();
        await _app.DisposeAsync();
        _connection.Dispose();
    }

    private sealed class TestTenant(string id) : ITenantContext
    {
        public TenantInfo? Tenant { get; } = new(id, id, TenantStatus.Active, [], "", "");
        public string? ResolvedBy => "test";
    }
}

/// <summary>Nobody is ever signed in: the admin endpoints must answer 401.</summary>
public sealed class NobodyHandler(Microsoft.Extensions.Options.IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override Task<AuthenticateResult> HandleAuthenticateAsync() => Task.FromResult(AuthenticateResult.NoResult());
}

/// <summary>
/// SQLite cannot sort a DateTimeOffset; the real engines can (MySQL stores them as UTC, see the platform's TenantDbContext).
/// For the tests only, every DateTimeOffset is stored as UTC ticks, which sorts.
/// </summary>
public sealed class SqliteDateTimeOffsetCustomizer(ModelCustomizerDependencies dependencies) : ModelCustomizer(dependencies)
{
    public override void Customize(Microsoft.EntityFrameworkCore.ModelBuilder modelBuilder, DbContext context)
    {
        base.Customize(modelBuilder, context);
        var plain = new ValueConverter<DateTimeOffset, long>(v => v.UtcTicks, v => new DateTimeOffset(v, TimeSpan.Zero));
        var nullable = new ValueConverter<DateTimeOffset?, long?>(v => v.HasValue ? v.Value.UtcTicks : null, v => v.HasValue ? new DateTimeOffset(v.Value, TimeSpan.Zero) : null);
        foreach (var property in modelBuilder.Model.GetEntityTypes().SelectMany(e => e.GetProperties()))
        {
            if (property.ClrType == typeof(DateTimeOffset)) property.SetValueConverter(plain);
            else if (property.ClrType == typeof(DateTimeOffset?)) property.SetValueConverter(nullable);
        }
    }
}
