# Audience: privacy, retention and runbook

**Status: DRAFT for the user and a lawyer.** Nothing here is legal advice. Texts marked *draft* are proposals; the
consent wording itself is in `ConsentWording.cs` (`ConsentWording.Version`), and the Site pages stay switched off
(`Site:Audience:Enabled` = false) until it is approved.

## 1. What is stored, where, for how long

| Data | Where | Why | Kept |
| --- | --- | --- | --- |
| Email address, language, status, sign-up and confirmation times | `subscribers` (the tenant's database, schema `audience`) | To send the newsletter and to keep an unsubscribed address suppressed | While the newsletter consent is in force. An unsubscribed or erased reader is deleted **24 months** later (`Audience:ConsentRetentionMonths`), with their consent records and log lines |
| Consent record per kind (newsletter, ad ID): granted at, wording version, withdrawn at | `consents` | Proof of what was agreed | While the consent is in force; dropped by an erase; deleted with the reader after the retention period (below) |
| Consent log: kind, event (granted, withdrawn, erased), wording version, source, time, reader **id** | `consent_log`, append-only | Proof of consent after an erase | **24 months** after the reader unsubscribed or was erased (`Audience:ConsentRetentionMonths`, **a proposal: the controller decides**, §6). It holds no email and no IP address |
| Confirmation token nonce | `subscribers` | Single-use confirmation link | Until used or erased |
| An unconfirmed sign-up | `subscribers` | Double opt-in | **7 days** (`Audience:UnconfirmedRetentionDays`), then deleted by the hourly sweep |
| Rate-limit counters | In memory, per replica, **hashes** of address and client | Abuse limits | An hour; lost on restart |

**The retention rule** (one rule, per reader, no email involved): a reader whose status is *Unsubscribed* or *Erased* for longer than `Audience:ConsentRetentionMonths` months (default **24**; `0` keeps everything forever) is deleted completely: the address or erase placeholder, the consent records and every consent log line. A reader with a consent in force is never touched, and a reader who signs up again after unsubscribing is no longer closed. It runs in the hourly job. `Audience:RetentionDryRun=true` makes the job only count and log; Overview shows the same dry-run count (`GET /api/audience/retention`, `audience.read`). The deployment sets the period on the Host Modules page.

**Never stored:** IP addresses (the per-client limit holds only a hash, in memory), the email in any log, the email hash
(the UID2 hash is made in the reader's browser and kept only in that browser's `localStorage`), tokens in logs.

**Browser-side (first-party, only for a reader who ticked the ad-ID box and confirmed):** `mudtail.audience.v1` with the
hash of the address, and the UID2 token Prebid keeps (`mudtail_uid2*`). Both are deleted by the opt-out buttons.

**Third parties:** the UID2 operator receives the hash (from the browser, only with both consents and personalised TCF
consent) and returns a token; bidders receive the token, never the email or hash. The mail service delivers the mails.

## 2. Privacy policy section (draft)

> **Newsletter and ad ID.** If you sign up for our newsletter we store your email address, your language, the time you
> signed up and confirmed, and what you agreed to (with the version of the wording you saw). We use the address to send
> the newsletter you asked for. Nothing starts until you confirm by the link in the first email; unconfirmed addresses
> are deleted after 7 days.
>
> **Ad ID (optional, separate).** Only if you tick the second box, your browser turns your email address into a scrambled
> code (a hash) and sends it to the UID2 service, which returns an anonymous token that advertisers may use to show you
> relevant ads. We do not send your email or its hash to advertisers. This is only used when you also gave advertising
> consent in the cookie banner. You can stop it at any time with the link in every newsletter (or here: *link*), and at
> the UID2 service's own opt-out page (*link*).
>
> **Your rights.** You can unsubscribe at any time. You can ask us to show or delete the data we hold about you: write to
> *contact address*. Deleting removes your address and consent records; we keep an anonymous count and a record of consents
> that holds no email or IP address. Controller: *name and address*. We keep the record of your consent for 24 months after you unsubscribe or ask us to delete your data, then delete it completely. *(period: to be confirmed by the controller)*

الصيغة العربية (مسودة): **النشرة البريدية والمعرّف الإعلاني.** عند اشتراكك نخزّن بريدك الإلكتروني ولغتك ووقت الاشتراك والتأكيد وما وافقت عليه
(مع نسخة الصيغة التي رأيتها)، ونستخدم العنوان لإرسال النشرة التي طلبتها. لا يبدأ شيء قبل أن تؤكد برابط الرسالة الأولى، وتُحذف العناوين غير المؤكَّدة بعد 7 أيام.
**المعرّف الإعلاني (اختياري ومنفصل):** إذا حدّدت الخيار الثاني فقط يحوّل متصفحك بريدك إلى رمز مشفّر (hash) ويرسله إلى خدمة UID2 التي تعيد رمزًا مجهولًا قد
يستخدمه المعلنون لعرض إعلانات مناسبة. لا نرسل بريدك ولا الرمز المشفّر إلى المعلنين، ولا يُستخدم إلا إذا وافقت أيضًا على الإعلانات في شريط الموافقة.
يمكنك إيقافه في أي وقت من الرابط في كل نشرة ومن صفحة إلغاء الاشتراك لدى UID2. **حقوقك:** يمكنك إلغاء الاشتراك في أي وقت، وطلب الاطلاع على بياناتك أو حذفها بمراسلتنا؛
يزيل الحذف عنوانك وسجلات موافقتك، ونحتفظ بعدد مجهول وبسجل موافقات لا يحتوي على بريد أو عنوان IP. المتحكّم في البيانات: *الاسم والعنوان*. نحتفظ بسجل موافقتك 24 شهرًا بعد إلغاء اشتراكك أو طلبك حذف بياناتك، ثم نحذفه نهائيًا. *(المدة: يؤكدها المتحكّم في البيانات)*.

## 3. Runbook: a reader's request

All in the admin pages (**Audience** in the menu; `audience.read` to look, `audience.manage` to erase and export).

- **"Show me my data" (access).** Readers → search the address. You see status, language, sign-up date and whether the
  newsletter and ad ID are active. Consent log → the entries for that reader (the log shows the first 8 characters of the
  reader's id; the API filters by the full id: `GET /api/audience/consent-log?subscriberId=`). Send both to the reader from
  the address on record, never to another address. Identity check: the reader writes from the address, or confirms by the
  mail link (Site sign-up again sends a fresh link).
- **"Correct my address".** Erase the old one, ask the reader to sign up again (double opt-in).
- **"Delete my data" (erasure).** Readers → find → **Erase** → confirm. Permanent: address, tokens and consent records go;
  the consent log keeps its rows plus one `erased`. Old mail links stop working. Tell the reader it is done. If they also
  used the ad ID, tell them the UID2 operator's opt-out page covers the token they already hold.
- **"Stop the ads, keep the newsletter".** The reader uses `/newsletter/ad-id` (link in every mail). An admin cannot do this
  for them: consent withdrawal is theirs.
- **Unsubscribe by mail.** The footer link; or the reader replies and an admin erases (loses suppression; prefer to leave
  the reader `Unsubscribed`, which keeps the address from being mailed again).
- **Export for sending.** Overview → Prepare the file → download: confirmed newsletter addresses only, one `email` column.
  Use it for the newsletter only. It holds personal data: do not leave copies.

## 4. Runbook: operations

- **Go-live checklist.** (1) Wording approved and `ConsentWording.Version` set; (2) privacy policy section live, contact,
  controller and retention filled in; (3) `Audience:TokenKey` set (a long random secret per environment; without it
  sign-up answers 503); (4) the host's mail server configured (`Mail` settings or `ConnectionStrings:mail`) and a platform release with
  `ITransactionalMail`; without them the module falls back to a logging fake and **nothing is sent**; (5) `Audience:SiteBaseUrl` = the public site's address; (6) `Audience:ClientIpHeader` and
  `Site:Audience:ClientIpHeader` the same header, stripped from outside requests by the front end; (7) grants: who gets
  `audience.read` / `audience.manage`; (8) UID2: the Ads Server's `prebid.uid2` (public key and subscription id from the
  UID2 integration environment first, production only after the policy is live); (9) `Site:Audience:Enabled` = true.
- **Rotating `Audience:TokenKey`.** It signs every link. Changing it **invalidates every link already mailed**, including
  the unsubscribe links in past newsletters. Do it only after a leak; if so, resend nothing automatically and tell readers
  they can use the sign-up page again, and keep the old key until the new mail footers are the only ones in circulation if
  that is acceptable.
- **A breach (database or key leak).** Treat the address list as exposed: rotate the key, notify the authority within the
  legal period (72 hours under the GDPR) and the readers if required, and record it. The consent log holds no email.
- **Retention job.** Hourly per active tenant (`Audience:SweepInterval`); `Pending` in the overview should stay small. It also applies the consent retention rule (§1). **Before the first real run on a live tenant:** read the dry-run count on Overview (or set `Audience:RetentionDryRun=true` for a day and read the log line "dry run, would delete …"), then turn the dry run off. Deletion is permanent and logs only counts.
- **Backups.** An erase must also leave backups within a stated period: *to decide with the database operator*.

## 5. Not covered yet

A real send tried against a mail server; a lab with a fake UID2 operator; automatic per-reader data
export; a self-service "delete my data" page for readers (today an admin does it on request).

## 6. Decisions for the user and the lawyer

1. **The retention period.** The default is 24 months after the reader unsubscribed or was erased (long enough to answer a complaint, short enough to be minimal). Confirm it or set another value, or `0` to keep forever; update the policy text to match. A shorter period for erased readers than for unsubscribed ones is possible but not built.
2. Controller's name and contact; Saudi PDPL and EU/UK wording review of both texts.
3. Whether readers get a self-service "delete my data" page (needs a signed link).
4. The backup retention for erased data.
