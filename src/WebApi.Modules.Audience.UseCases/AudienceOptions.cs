namespace soft.square.net.WebApi.Modules.Audience.UseCases;

/// <summary>Module settings (section <c>Audience</c>; defaults in the manifest, changed on the Host Modules page).</summary>
public sealed class AudienceOptions
{
    /// <summary>
    /// The secret every token key is derived from (one key per tenant, see <c>TokenKeys</c>): at least 32 characters,
    /// random, set per environment. It is never logged and has no default; while it is empty the public endpoints
    /// answer 503 and nothing is sent.
    /// </summary>
    public string TokenKey { get; set; } = "";

    /// <summary>How long a confirmation link works, in hours.</summary>
    public int ConfirmationHours { get; set; } = 48;

    /// <summary>Sign-ups still unconfirmed after this many days are deleted by the background job.</summary>
    public int UnconfirmedRetentionDays { get; set; } = 7;

    /// <summary>How often the background job runs; zero or less turns it off.</summary>
    public TimeSpan SweepInterval { get; set; } = TimeSpan.FromHours(1);

    /// <summary>Sign-up requests one client address may make per hour (429 above it). Held in memory only, hashed.</summary>
    public int SubscribeIpPerHour { get; set; } = 10;

    /// <summary>Sign-up requests for one email per hour; above it the request is answered as always but nothing is sent.</summary>
    public int SubscribeEmailPerHour { get; set; } = 3;

    /// <summary>Minutes before a subscriber can be sent another confirmation mail.</summary>
    public int ConfirmationCooldownMinutes { get; set; } = 5;

    /// <summary>The public site the links in mails point to (e.g. <c>https://news.example.com</c>); empty gives relative links.</summary>
    public string SiteBaseUrl { get; set; } = "";

    /// <summary>The Site pages the mail links open (PR 2 of the plan); <c>{token}</c> is replaced.</summary>
    public string ConfirmPath { get; set; } = "/newsletter/confirm?token={token}";

    public string UnsubscribePath { get; set; } = "/newsletter/unsubscribe?token={token}";

    /// <summary>Development only: the fake mailer also logs the links (they hold the tokens). Keep it off elsewhere.</summary>
    public bool LogMailLinks { get; set; }

    /// <summary>The largest page a list returns.</summary>
    public int MaxPageSize { get; set; } = 100;
}
