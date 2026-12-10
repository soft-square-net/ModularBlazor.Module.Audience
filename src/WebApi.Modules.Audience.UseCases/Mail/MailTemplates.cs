using System.Net;

namespace soft.square.net.WebApi.Modules.Audience.UseCases.Mail;

/// <summary>
/// The texts of the module's mails, Arabic (the default) and English: the double opt-in confirmation, and the footer
/// every newsletter mail carries with the unsubscribe link. DRAFTS, like the consent wording: review before public use.
/// </summary>
public static class MailTemplates
{
    public static AudienceMail Confirmation(Guid subscriberId, string to, string language, string confirmUrl, string unsubscribeUrl, bool adId)
    {
        var en = language == "en";
        var subject = en ? "Please confirm your newsletter sign-up" : "يرجى تأكيد اشتراكك في النشرة البريدية";
        var paragraphs = new List<string>
        {
            en ? "Hello," : "مرحبًا،",
            en ? "Someone, hopefully you, asked to receive our newsletter at this address. To confirm, press the button (the link works once, for 48 hours)."
               : "طلب أحدهم، ونأمل أنك أنت، الاشتراك في نشرتنا البريدية على هذا العنوان. للتأكيد اضغط الزر (يعمل الرابط مرة واحدة ولمدة 48 ساعة)."
        };
        if (adId)
            paragraphs.Add(en
                ? "You also asked to use your email as an anonymous ad ID (UID2). Confirming this mail confirms that choice too; you can withdraw it at any time."
                : "طلبتَ أيضًا استخدام بريدك كمعرّف إعلاني مجهول (UID2). تأكيد هذه الرسالة يؤكد هذا الاختيار أيضًا، ويمكنك سحبه في أي وقت.");
        var notes = new List<string>
        {
            en ? "If you did not ask for this, ignore this mail: nothing happens without the confirmation." : "إذا لم تطلب ذلك فتجاهل هذه الرسالة: لا يحدث شيء دون التأكيد.",
            FooterText(language, unsubscribeUrl)
        };
        return new AudienceMail(subscriberId, to, en ? "en" : "ar", subject, paragraphs, en ? "Confirm my email" : "تأكيد بريدي", confirmUrl, notes, unsubscribeUrl);
    }

    /// <summary>The footer for every newsletter mail: why you got it, and the unsubscribe link.</summary>
    public static string FooterText(string language, string unsubscribeUrl) => language == "en"
        ? "You get this mail because you signed up for the newsletter. Unsubscribe (and withdraw every consent) at any time: " + unsubscribeUrl
        : "وصلتك هذه الرسالة لأنك اشتركت في النشرة البريدية. يمكنك إلغاء الاشتراك (وسحب كل موافقاتك) في أي وقت من هنا: " + unsubscribeUrl;

    public static string FooterHtml(string language, string unsubscribeUrl)
    {
        var en = language == "en";
        var url = WebUtility.HtmlEncode(unsubscribeUrl);
        return en
            ? $"You get this mail because you signed up for the newsletter. <a href=\"{url}\">Unsubscribe</a> (and withdraw every consent) at any time."
            : $"وصلتك هذه الرسالة لأنك اشتركت في النشرة البريدية. يمكنك <a href=\"{url}\">إلغاء الاشتراك</a> (وسحب كل موافقاتك) في أي وقت.";
    }
}
