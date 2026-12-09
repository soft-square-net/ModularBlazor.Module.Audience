# ModularBlazor.Module.Audience

Audience: a newsletter sign-up for a [ModularBlazor](https://github.com/soft-square-net/ModularBlazor.Platform)
tenant, with double opt-in and an optional, separate consent to use the reader's email as an **anonymous ad ID
(UID2)**. It holds the reader data (emails and consents) in the cloud next to Readers, as its own small service. Not
accounts: an email, no password, no session.

> **Status: backend only (PR 1 of 4).** See "Not built yet". The consent wording below is a **draft**: it has not been
> reviewed by a lawyer or approved by the data controller and must not be shown to the public before it is.

Design note: `uid2-reader-signup-design.md` (MudTail docs). Module id, route prefix and database schema are `audience`;
permissions `audience.read` and `audience.manage`.

## What is stored

Per tenant (each tenant has its own database, schema `audience`):

| Table | Holds |
| --- | --- |
| `subscribers` | the email (normalised: trimmed, Unicode NFC, lower case; unique per tenant), status (`pending`, `confirmed`, `unsubscribed`, `erased`), language (`ar`/`en`, the language of the mails), created / confirmed / unsubscribed / erased time, the nonce and expiry of the confirmation link in force, the time of the last confirmation mail |
| `consents` | one row per consent *record*: kind (`newsletter` or `ad-id`), wording version shown, source (`signup-form`), requested time, **granted time** (set only by the confirmation link), withdrawn time. A row without a granted time is a request, not a consent. A new grant after a withdrawal is a new row |
| `consent_log` | append-only: granted / withdrawn / erased events with kind, wording version, source and time. A subscriber is only an id here, never an email |

No consent is ever pre-ticked or granted by default. Signing up grants nothing; the confirmation link grants exactly
what the form asked for. The ad-ID consent can only be asked together with the newsletter.

## What is never stored

- **No IP address, user agent or any device data**, in the database or in logs. The per-client rate limit keeps a
  SHA-256 hash of the address in memory for an hour, per replica; it is lost on restart.
- **No email in logs.** Logs name a subscriber by id; the logging mediator behaviour logs message type names only; the
  fake mailer logs id and subject only.
- **No hash of the email.** UID2 hashing happens in the reader's browser (later PRs); no secret or hash lives here.
- The token key and the tokens are never logged (the development switch `Audience:LogMailLinks` is the one exception,
  see below, and is off by default).
- Unconfirmed sign-ups are not kept: see retention.

## Retention and erase

- **Unconfirmed sign-ups are deleted after 7 days** (`Audience:UnconfirmedRetentionDays`) by a background job that runs
  hourly in every active tenant (`Audience:SweepInterval`, 0 turns it off). They never held a consent, so nothing is
  logged or kept.
- **Unsubscribe** withdraws every consent but keeps the email (so the address stays suppressed) until an admin erases it.
- **Erase is permanent** (`DELETE /subscribers/{id}`, `audience.manage`): the email becomes a placeholder that is not an
  address, the language, the tokens and the consent records are dropped, and the row stays only as an anonymous count
  ("erased"). The consent log keeps its rows (they hold no email: proof of what was agreed) plus one `erased` row.
  Old links of an erased subscriber do nothing. The same address may sign up again as a new subscriber.

## Endpoints (under `/api/audience`)

Anonymous (the tenant comes from the host name or `X-Tenant`), `/public/...`:

| Route | Does |
| --- | --- |
| `GET /public/wording?lang=` | The consent texts in force (draft) and `version`, for the sign-up form to show. Cached 60 s |
| `POST /public/subscribe` `{ email, language, newsletter, adId, wordingVersion? }` | Starts the double opt-in. `newsletter` must be true; `adId` only with it. **Always `202` with the same body** whether the address is new, known, confirmed, unsubscribed, rate-limited or the mail failed; it never reveals whether an address exists. Refused with 400 only for a malformed request (bad address, no newsletter, ad ID without newsletter), 429 past the per-client limit, 503 while `Audience:TokenKey` is not set. When `wordingVersion` is sent and is not the version in force: 409, nothing stored (the form is older than the wording) |
| `GET /public/confirm?token=` | Confirms the address and records the consent time and wording version. Single use, 48 hours. `200 { language, newsletter, adId, wordingVersion }`; 400 for a bad, used or expired link |
| `POST /public/unsubscribe?token=` | Withdraws the newsletter and the ad-ID consent. `204`; repeating it, or using it after an erase, is `204` |
| `POST /public/withdraw-ad-id?token=` | Withdraws only the ad-ID consent. `204` |

Admin (signed in, with the permission):

| Route | Permission | Does |
| --- | --- | --- |
| `GET /subscribers?search=&status=&page=&pageSize=` | `audience.read` | one page, newest first; `search` is a part of the email; erased rows are not listed |
| `GET /subscribers/export` | `audience.manage` | CSV of confirmed newsletter subscribers: one column, `email` |
| `DELETE /subscribers/{id}` | `audience.manage` | erase for good |
| `GET /consent-log?subscriberId=&kind=&page=&pageSize=` | `audience.read` | the consent log, newest first |
| `GET /counts` | `audience.read` | by status, erased count, consents in force |

**Tokens.** `base64url(payload).base64url(HMAC-SHA256)`; the key is derived per tenant from the secret
`Audience:TokenKey` (HMAC of the tenant id), so a token of one tenant fails in another. The signature is compared in
constant time before the payload is read. The confirmation token carries an expiry and a nonce; the nonce is also stored
on the subscriber and cleared when used, which makes the link single-use, and a newer request replaces it. The
unsubscribe ("manage") token does not expire: it is in the footer of every mail and must always work.

**Rate limits.** Per client address (`Audience:SubscribeIpPerHour`, 10: 429 above it) and per email
(`Audience:SubscribeEmailPerHour`, 3: above it the same 202, nothing sent), plus a cooldown per subscriber
(`Audience:ConfirmationCooldownMinutes`, 5). The limits are in memory per replica, a brake against floods rather than a
record.

**Known limits.** `GET /confirm` has a side effect (it was specified as a GET); a mail scanner that opens links can
confirm a sign-up, and the Site page (PR 2) should call it only after a page load of its own. The answer time of
`/subscribe` can differ between a new and a known address; send mail from a queue in the real sender to even it out.

## Mail

`IAudienceMailer` sends one `AudienceMail` (subscriber id, address, subject, text, HTML). Templates, Arabic (default)
and English, are in `MailTemplates`: the confirmation mail and the footer with the unsubscribe link that every newsletter
mail must carry. The only implementation is `LoggingAudienceMailer`, a development fake that logs the subscriber id and
the subject and sends nothing. With `Audience:LogMailLinks=true` it also logs the link (so a developer can click through
the double opt-in); that link holds a token, so keep it off outside development.

> **TODO (real mail sender):** implement `IAudienceMailer` over the platform's mail module and register it in
> `Configurations/ServiceConfigs.cs` instead of the fake. Not built.

## Consent wording (DRAFT)

`src/WebApi.Modules.Audience.Core/ConsentWording.cs` holds both texts, Arabic and English, and
`ConsentWording.Version` (recorded with every consent; change a text, change the version). **These are drafts for the
user and a lawyer to approve before public use** (EU/UK GDPR, Saudi PDPL, privacy policy, retention period, who is the
controller).

- Newsletter checkbox: agree to receive the newsletter by email; unsubscribe any time with the link in every email.
- Ad-ID checkbox: use my email as an anonymous ad ID (UID2); my browser turns it into a scrambled code (a hash) and
  sends it to the UID2 service; advertisers and bidders never see my email or its hash; I can withdraw at any time and
  stay on the newsletter.

## Settings (section `Audience`)

| Key | Default | |
| --- | --- | --- |
| `TokenKey` | none | **Required.** At least 32 random characters, per environment; never logged. Empty: public endpoints answer 503 |
| `ConfirmationHours` | 48 | life of a confirmation link |
| `UnconfirmedRetentionDays` | 7 | |
| `SweepInterval` | `01:00:00` | retention job; 0 turns it off |
| `SubscribeIpPerHour` / `SubscribeEmailPerHour` / `ConfirmationCooldownMinutes` | 10 / 3 / 5 | |
| `SiteBaseUrl`, `ConfirmPath`, `UnsubscribePath` | empty, `/newsletter/confirm?token={token}&lang={lang}`, `/newsletter/unsubscribe?token={token}&lang={lang}` | where the mail links point (the Site pages of PR 2; `{lang}` is `ar` or `en`) |
| `ClientIpHeader` | empty | the header that names the reader's address for the per-client limit when Site calls this module for the reader (e.g. `X-Client-IP`). Empty: the connection's address. Set it only if your front end sets the header and strips it from outside requests |
| `LogMailLinks` | false | development only |
| `MaxPageSize` | 100 | |

## Languages

Mails and consent wording are in Arabic (the default) and English. There is no admin UI yet; its texts, with
`i18n/ar.json`, come with the admin pages (PR 4). Permission descriptions are English, as in the other modules.

## Building

```bash
dotnet build ModularBlazor.Module.Audience.slnx
```

```bash
dotnet test ModularBlazor.Module.Audience.slnx
```

The platform packages come from the soft-square-net GitHub Packages feed, which needs a token to restore:
`GITHUB_PACKAGES_TOKEN` (`NuGet.Config` reads it; classic personal access token with `read:packages`). The platform
version is pinned in `global.json`.

| Tests | What |
| --- | --- |
| `UnitTests` | normalisation, the consent rules, token signing / expiry / replay / tenant and key separation, erase, the limiter, mail templates |
| `IntegrationTests` | the real route table, mediator and handlers in an in-process server over SQLite (public endpoints end to end; admin endpoints answer 401 unauthenticated; admin use cases directly), unique email, tenant isolation, retention, erase, and the shape of the four engines' migration sets |

Add a migration for every engine after a model change, and export the OpenAPI document after an endpoint change (the
typed client in `src/WebApi.Modules.Audience.Client` is generated from it); both scripts are in a
[Platform](https://github.com/soft-square-net/ModularBlazor.Platform) checkout:

```powershell
./src/WebApi/scripts/Add-Migration.ps1 -Project <this repo>/src/WebApi.Modules.Audience.Infrastructure -Name <Name> `
    -MigrationsDir Data/Migrations -Namespace soft.square.net.WebApi.Modules.Audience.Infrastructure.Data.Migrations
```

```powershell
./src/WebApi/scripts/Export-ModuleOpenApi.ps1 -Project <this repo>/src/WebApi.Modules.Audience.Web -ModuleId audience `
    -Output <this repo>/src/openapi/audience.json
```

See `docs/clean-architecture.md` for the layers and the playground (`playground/`, an Aspire AppHost with a throwaway
token key and `LogMailLinks` on) for running it inside a platform.

## Not built yet

- **Site pages** (sign-up form, confirmation, opt-out) — PR 2.
- **MudTail UID2 wiring** (`uid2IdSystem`, client-side hashing, opt-out clearing) — PR 3.
- **Admin pages** (`WebApi.Modules.Audience.Admin`, `/audience`: overview and export, readers with erase, consent log; English and Arabic) and the privacy/retention/runbook docs ([docs/privacy-and-operations.md](docs/privacy-and-operations.md)) — PR 4.
- **The real mail sender** (only the logging fake exists).
- Newsletter sending itself (this module stores who may be mailed; it does not compose or send newsletters).
