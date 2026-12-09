namespace soft.square.net.WebApi.Modules.Audience.Core.SubscriberAggregate;

/// <summary>What a confirmation attempt came to.</summary>
public enum ConfirmOutcome { Confirmed, Invalid, Expired }

/// <summary>
/// A newsletter subscriber of one tenant: a normalised email (unique per tenant), its status, the language of the
/// mails and its consents, each its own <see cref="ConsentRecord"/>. No consent is ever granted by default and none
/// by signing up alone: the confirmation link grants what was asked for. No IP address, user agent or other trace of
/// the reader's device is stored here.
/// <para>Rules throw <see cref="DomainException"/> (the endpoints answer 409). Methods that change consents return the
/// <see cref="ConsentLogEntry"/> rows the caller saves in the same save.</para>
/// </summary>
public sealed class Subscriber : AggregateRoot<Guid>, ITenantOwned
{
    private readonly List<ConsentRecord> _consents = [];

    private Subscriber() { } // EF Core

    public string TenantId { get; set; } = "";
    /// <summary>The normal form (see <see cref="EmailAddress"/>); after an erase, a placeholder that is not an address.</summary>
    public string Email { get; private set; } = "";
    public SubscriberStatus Status { get; private set; }
    /// <summary><c>ar</c> or <c>en</c>: the language of the mails. Empty after an erase.</summary>
    public string Language { get; private set; } = "";
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? ConfirmedAt { get; private set; }
    public DateTimeOffset? UnsubscribedAt { get; private set; }
    public DateTimeOffset? ErasedAt { get; private set; }

    /// <summary>The single-use part of the confirmation token; cleared when used. Not the token itself.</summary>
    public string? ConfirmNonce { get; private set; }
    public DateTimeOffset? ConfirmExpiresAt { get; private set; }
    /// <summary>When a confirmation mail was last sent (a cooldown against mailing one address again and again).</summary>
    public DateTimeOffset? LastMailAt { get; private set; }

    public IReadOnlyList<ConsentRecord> Consents => _consents;

    public bool HasActive(string kind) => _consents.Any(c => c.Kind == kind && c.IsActive);
    public bool HasPending(string kind) => _consents.Any(c => c.Kind == kind && c.IsPending);

    public static string NormalizeLanguage(string? language) =>
        language is not null && language.StartsWith("en", StringComparison.OrdinalIgnoreCase) ? "en" : "ar";

    /// <summary>
    /// A new, unconfirmed subscriber who asked for the newsletter and, only with it, for the ad-ID consent. The newsletter
    /// is the sign-up; the ad ID cannot be asked for alone.
    /// </summary>
    public static Subscriber Register(string email, string? language, bool newsletter, bool adId, string source,
        string nonce, DateTimeOffset expiresAt, DateTimeOffset now)
    {
        var normal = EmailAddress.Normalize(email) ?? throw new DomainException("The email address is not valid.");
        var subscriber = new Subscriber
        {
            Id = Guid.NewGuid(),
            Email = normal,
            Language = NormalizeLanguage(language),
            Status = SubscriberStatus.Pending,
            CreatedAt = now
        };
        subscriber.Request(newsletter, adId, source, nonce, expiresAt, now);
        return subscriber;
    }

    /// <summary>
    /// A later sign-up of an address already known: asks again for what is not yet given. Returns true when a
    /// confirmation mail is due (a new request, with a fresh token); false when everything asked is already in force
    /// (or the address was erased), so nothing is sent. Withdrawn consents are asked for afresh (a new record).
    /// </summary>
    public bool Request(bool newsletter, bool adId, string source, string nonce, DateTimeOffset expiresAt, DateTimeOffset now)
    {
        if (Status == SubscriberStatus.Erased) return false;
        if (adId && !newsletter) throw new DomainException("The ad-ID consent can only be given together with the newsletter.");
        if (!newsletter) throw new DomainException("Choose the newsletter to sign up.");

        var due = false;
        foreach (var kind in ConsentKind.Kinds)
        {
            if (kind == ConsentKind.AdId && !adId) continue;
            if (HasActive(kind)) continue;
            if (_consents.FirstOrDefault(c => c.Kind == kind && c.IsPending) is { } pending)
                pending.Refresh(ConsentWording.Version, source, now);
            else
                _consents.Add(new ConsentRecord(kind, ConsentWording.Version, source, now));
            due = true;
        }
        if (!due) return false;

        ConfirmNonce = nonce;
        ConfirmExpiresAt = expiresAt;
        LastMailAt = now;
        return true;
    }

    /// <summary>True when a confirmation mail went out less than <paramref name="cooldown"/> ago.</summary>
    public bool MailedRecently(TimeSpan cooldown, DateTimeOffset now) => LastMailAt is { } last && now - last < cooldown;

    /// <summary>
    /// Uses the confirmation: <paramref name="nonce"/> must be the one in force and unused (a link works once), and
    /// not past its expiry. Then every consent asked for is granted at <paramref name="now"/> with the wording
    /// version shown, and the subscriber is confirmed.
    /// </summary>
    public ConfirmOutcome Confirm(string nonce, DateTimeOffset now, out IReadOnlyList<ConsentLogEntry> log)
    {
        log = [];
        if (Status == SubscriberStatus.Erased || ConfirmNonce is null ||
            !System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
                System.Text.Encoding.UTF8.GetBytes(ConfirmNonce), System.Text.Encoding.UTF8.GetBytes(nonce)))
            return ConfirmOutcome.Invalid;
        if (ConfirmExpiresAt is not { } expires || now >= expires) return ConfirmOutcome.Expired;

        var entries = new List<ConsentLogEntry>();
        foreach (var consent in _consents.Where(c => c.IsPending))
        {
            consent.Grant(now);
            entries.Add(new ConsentLogEntry(Id, consent.Kind, ConsentEvent.Granted, consent.WordingVersion, consent.Source, now));
        }
        Status = SubscriberStatus.Confirmed;
        ConfirmedAt ??= now;
        UnsubscribedAt = null;
        ConfirmNonce = null;
        ConfirmExpiresAt = null;
        log = entries;
        return ConfirmOutcome.Confirmed;
    }

    /// <summary>Withdraws every consent (and any open request) and stops the newsletter. Repeating it changes nothing.</summary>
    public IReadOnlyList<ConsentLogEntry> Unsubscribe(DateTimeOffset now)
    {
        if (Status == SubscriberStatus.Erased) return [];
        var log = WithdrawWhere(_ => true, now);
        if (Status != SubscriberStatus.Unsubscribed) UnsubscribedAt = now;
        Status = SubscriberStatus.Unsubscribed;
        ConfirmNonce = null;
        ConfirmExpiresAt = null;
        return log;
    }

    /// <summary>Withdraws only the ad-ID consent; the newsletter stays. Repeating it changes nothing.</summary>
    public IReadOnlyList<ConsentLogEntry> WithdrawAdId(DateTimeOffset now) =>
        Status == SubscriberStatus.Erased ? [] : WithdrawWhere(c => c.Kind == ConsentKind.AdId, now);

    /// <summary>
    /// The erase, for good: the email becomes a placeholder, the language, the tokens and the consent records are
    /// dropped, and what remains is the anonymous row (a count) plus one log entry saying it happened. The log rows
    /// written earlier stay: they hold no email.
    /// </summary>
    public IReadOnlyList<ConsentLogEntry> Erase(DateTimeOffset now)
    {
        if (Status == SubscriberStatus.Erased) return [];
        var log = new List<ConsentLogEntry>();
        foreach (var consent in _consents.Where(c => c.IsActive))
            log.Add(new ConsentLogEntry(Id, consent.Kind, ConsentEvent.Withdrawn, consent.WordingVersion, "erase", now));
        log.Add(new ConsentLogEntry(Id, ConsentKind.All, ConsentEvent.Erased, ConsentWording.Version, "erase", now));

        Email = EmailAddress.ErasedPlaceholder(Id);
        Language = "";
        Status = SubscriberStatus.Erased;
        ErasedAt = now;
        ConfirmedAt = null;
        UnsubscribedAt = null;
        ConfirmNonce = null;
        ConfirmExpiresAt = null;
        LastMailAt = null;
        _consents.Clear();
        return log;
    }

    private List<ConsentLogEntry> WithdrawWhere(Func<ConsentRecord, bool> which, DateTimeOffset now)
    {
        var log = new List<ConsentLogEntry>();
        foreach (var consent in _consents.Where(c => (c.IsActive || c.IsPending) && which(c)).ToArray())
        {
            var wasActive = consent.IsActive;
            consent.Withdraw(now);
            if (wasActive) log.Add(new ConsentLogEntry(Id, consent.Kind, ConsentEvent.Withdrawn, consent.WordingVersion, "withdraw", now));
        }
        return log;
    }
}
