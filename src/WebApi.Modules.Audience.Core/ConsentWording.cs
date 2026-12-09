namespace soft.square.net.WebApi.Modules.Audience.Core;

/// <summary>
/// DRAFT consent wording, Arabic and English, in one file. Written by the developers, NOT approved by a lawyer or by
/// the data controller: the texts must be reviewed (EU/UK GDPR, Saudi PDPL, the privacy policy) before any public use.
/// <para><see cref="Version"/> is recorded with every consent. Change a text, change the version: a consent given
/// under an older wording keeps pointing at the text the reader actually saw. The sign-up form shows exactly these
/// texts, with two separate, unticked checkboxes.</para>
/// </summary>
public static class ConsentWording
{
    /// <summary>The wording version of both texts. Bump it with every change to a text below.</summary>
    public const string Version = "2026-12-draft-1";

    public const string NewsletterAr =
        "أوافق على أن يرسل لي هذا الموقع نشرته البريدية على بريدي الإلكتروني. يمكنني إلغاء الاشتراك في أي وقت من الرابط الموجود في كل رسالة.";

    public const string NewsletterEn =
        "I agree to receive this site's newsletter by email. I can unsubscribe at any time with the link in every email.";

    public const string AdIdAr =
        "أوافق على استخدام بريدي الإلكتروني كمعرّف إعلاني مجهول (UID2). يحوّل متصفحي بريدي إلى رمز مشفّر ويرسله إلى خدمة UID2 لتصدر معرّفًا مجهولًا متغيرًا يساعد على عرض إعلانات أنسب لي. لا يرى المعلنون ولا شركاؤهم بريدي الإلكتروني ولا الرمز المشفّر الخاص به. يمكنني سحب موافقتي في أي وقت، ويبقى اشتراكي في النشرة كما هو.";

    public const string AdIdEn =
        "I agree to use my email as an anonymous ad ID (UID2). My browser turns my email into a scrambled code (a hash) and sends it to the UID2 service, which returns an anonymous ID that changes over time and helps show me better-matched ads. Advertisers and ad bidders never see my email or its hash. I can withdraw this at any time, and my newsletter stays as it is.";

    /// <summary>The text of one checkbox in a language (<c>ar</c> or <c>en</c>; anything else gets Arabic, the platform's default).</summary>
    public static string Text(string kind, string? language) => (kind, IsEnglish(language)) switch
    {
        (SubscriberAggregate.ConsentKind.Newsletter, true) => NewsletterEn,
        (SubscriberAggregate.ConsentKind.Newsletter, false) => NewsletterAr,
        (SubscriberAggregate.ConsentKind.AdId, true) => AdIdEn,
        (SubscriberAggregate.ConsentKind.AdId, false) => AdIdAr,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "No consent of this kind.")
    };

    private static bool IsEnglish(string? language) =>
        language is not null && language.StartsWith("en", StringComparison.OrdinalIgnoreCase);
}
