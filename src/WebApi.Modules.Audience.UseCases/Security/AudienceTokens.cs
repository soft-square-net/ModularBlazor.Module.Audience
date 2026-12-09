using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using soft.square.net.WebApi.Contracts.Tenancy;

namespace soft.square.net.WebApi.Modules.Audience.UseCases.Security;

public enum TokenPurpose
{
    /// <summary>The double opt-in link: expires, and works once (its nonce is checked against the subscriber).</summary>
    Confirm,
    /// <summary>The link in every mail that unsubscribes or withdraws the ad-ID consent: no expiry, and repeating it is harmless.</summary>
    Manage
}

public enum TokenError { Malformed, BadSignature, WrongPurpose, Expired }

/// <summary>What a valid token says. <see cref="Nonce"/> is empty for a <see cref="TokenPurpose.Manage"/> token.</summary>
public sealed record TokenClaims(TokenPurpose Purpose, Guid SubscriberId, string Nonce, DateTimeOffset? ExpiresAt);

/// <summary>A token that checks out (<see cref="Claims"/>), or why it does not (<see cref="Error"/>).</summary>
public sealed record TokenCheck(TokenClaims? Claims, TokenError? Error)
{
    public bool IsValid => Claims is not null;
}

/// <summary>
/// Signs and checks the tokens in the mailed links: <c>base64url(payload) + "." + base64url(HMAC-SHA256)</c>, with
/// the payload <c>v1|purpose|subscriber|expiry|nonce</c>. The key is derived per tenant from the module's secret
/// (HMAC of the tenant id), so a token of one tenant never opens another's. The signature is compared in constant time,
/// before anything in the payload is read. The key and the tokens are never logged by this class.
/// <para>Single use is not decided here: the subscriber stores the nonce of the confirmation in force and clears it
/// when it is used (see <c>Subscriber.Confirm</c>).</para>
/// </summary>
public sealed class AudienceTokens(IOptions<AudienceOptions> options, ITenantContext tenant, TimeProvider clock)
{
    public const int MinKeyLength = 32;
    private const string Version = "v1";

    /// <summary>True when the secret is set and long enough to sign with.</summary>
    public bool IsConfigured => (options.Value.TokenKey?.Length ?? 0) >= MinKeyLength;

    public static string NewNonce() => Base64Url(RandomNumberGenerator.GetBytes(16));

    public string Issue(TokenPurpose purpose, Guid subscriberId, string nonce, DateTimeOffset? expiresAt)
    {
        var payload = Encoding.UTF8.GetBytes(string.Join('|', Version, purpose == TokenPurpose.Confirm ? "c" : "m",
            subscriberId.ToString("N"), expiresAt is { } e ? e.ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture) : "0", nonce));
        return Base64Url(payload) + "." + Base64Url(Sign(payload));
    }

    public TokenCheck Verify(string? token, TokenPurpose expected)
    {
        if (string.IsNullOrEmpty(token) || token.Length > 512) return Fail(TokenError.Malformed);
        var dot = token.IndexOf('.');
        if (dot < 1 || dot != token.LastIndexOf('.')) return Fail(TokenError.Malformed);

        byte[] payload, signature;
        try { payload = FromBase64Url(token[..dot]); signature = FromBase64Url(token[(dot + 1)..]); }
        catch (FormatException) { return Fail(TokenError.Malformed); }

        if (!CryptographicOperations.FixedTimeEquals(Sign(payload), signature)) return Fail(TokenError.BadSignature);

        var parts = Encoding.UTF8.GetString(payload).Split('|');
        if (parts.Length != 5 || parts[0] != Version || !Guid.TryParseExact(parts[2], "N", out var subscriber) ||
            !long.TryParse(parts[3], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var expiry))
            return Fail(TokenError.Malformed);

        var purpose = parts[1] switch { "c" => TokenPurpose.Confirm, "m" => TokenPurpose.Manage, _ => (TokenPurpose?)null };
        if (purpose is null) return Fail(TokenError.Malformed);
        if (purpose != expected) return Fail(TokenError.WrongPurpose);

        DateTimeOffset? expiresAt = expiry == 0 ? null : DateTimeOffset.FromUnixTimeSeconds(expiry);
        if (expiresAt is { } at && clock.GetUtcNow() >= at) return Fail(TokenError.Expired);
        return new TokenCheck(new TokenClaims(purpose.Value, subscriber, parts[4], expiresAt), null);
    }

    private static TokenCheck Fail(TokenError error) => new(null, error);

    private byte[] Sign(byte[] payload)
    {
        if (!IsConfigured) throw new InvalidOperationException("Audience:TokenKey is not set (at least 32 characters).");
        var tenantId = tenant.Tenant?.Id ?? throw new InvalidOperationException("Tokens are made and checked inside a tenant.");
        // One key per tenant: HMAC(master, "audience-token-key|" + tenant).
        var master = Encoding.UTF8.GetBytes(options.Value.TokenKey);
        var key = HMACSHA256.HashData(master, Encoding.UTF8.GetBytes("audience-token-key|" + tenantId));
        return HMACSHA256.HashData(key, payload);
    }

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[] FromBase64Url(string text)
    {
        var s = text.Replace('-', '+').Replace('_', '/');
        s = s.PadRight(s.Length + (4 - s.Length % 4) % 4, '=');
        return Convert.FromBase64String(s);
    }
}
