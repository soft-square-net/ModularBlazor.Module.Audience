using System.Globalization;
using System.Text;

namespace soft.square.net.WebApi.Modules.Audience.Core.SubscriberAggregate;

/// <summary>
/// Email normalisation and the shape check. The normal form (trimmed, Unicode NFC, lower case) is what is stored and
/// what uniqueness is decided on, so <c>Reader@Example.COM </c> and <c>reader@example.com</c> are one subscriber.
/// The check is deliberately conservative, not RFC 5322: one <c>@</c>, a local part that starts with a letter or digit
/// (so a CSV export cannot carry a spreadsheet formula), a domain with a dot and no empty label, and no spaces or
/// control characters. The real test of an address is the confirmation mail.
/// </summary>
public static class EmailAddress
{
    public const int MaxLength = 254;
    private const int MaxLocalLength = 64;

    /// <summary>The normal form, or null when the text is not an acceptable address.</summary>
    public static string? Normalize(string? email)
    {
        if (string.IsNullOrWhiteSpace(email)) return null;
        var text = email.Trim().Normalize(NormalizationForm.FormC).ToLowerInvariant();
        if (text.Length > MaxLength || text.Any(c => char.IsWhiteSpace(c) || char.IsControl(c))) return null;

        var at = text.IndexOf('@');
        if (at < 1 || at != text.LastIndexOf('@')) return null;
        var local = text[..at];
        var domain = text[(at + 1)..];

        if (local.Length > MaxLocalLength || !char.IsLetterOrDigit(local[0])) return null;
        foreach (var c in local)
            if (!char.IsLetterOrDigit(c) && "._%+-'".IndexOf(c) < 0) return null;
        if (local.Contains("..", StringComparison.Ordinal) || local[^1] == '.') return null;

        var labels = domain.Split('.');
        if (labels.Length < 2) return null;
        foreach (var label in labels)
        {
            if (label.Length is 0 or > 63 || label[0] == '-' || label[^1] == '-') return null;
            foreach (var c in label)
                if (!char.IsLetterOrDigit(c) && c != '-') return null;
        }
        return text;
    }

    /// <summary>The placeholder an erased subscriber's row keeps (no <c>@</c>, so it is never an address).</summary>
    public static string ErasedPlaceholder(Guid id) => "erased-" + id.ToString("N", CultureInfo.InvariantCulture);
}
