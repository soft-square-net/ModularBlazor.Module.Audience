# UID2 browser lab

A real Chromium, driven by Playwright, walks the whole ad-ID path with nothing mocked except the two outside services:

```
sign-up page (Module.Site's real HTML + CSP) → confirmation page → localStorage record
   → a post with MudTail's real ads plugin and real Prebid build (uid2IdSystem)
   → client-side token generation against a FAKE UID2 operator
```

| Part | Real or fake |
|---|---|
| Newsletter pages and their CSP | **Real**: written by `Module.Site`'s `AudiencePageDump` test |
| `mudtail.ads.site.js`, `mudtail.prebid.js` (Prebid 11.55 with `userId` + `uid2IdSystem`) | **Real**: the built bundles from the Platform checkout |
| UID2 operator (`operator.mjs`) | **Fake, real protocol**: `POST /v2/token/client-generate`, ECDH P-256 + AES-GCM, so Prebid's own code does the cryptography. Tokens are labelled `lab-uid2-…` and mean nothing anywhere |
| `/_audience/*` (`site.mjs`) | **Fake** of the four calls the pages make (subscribe 202, confirm 200, unsubscribe/withdraw 204). Module.Audience's own tests cover the real service |
| GPT (`gpt.js`) | **Stub** (every call a no-op); no ad is rendered |
| Consent | A stub `__tcfapi` in the TCF tests; none otherwise |

## Run

Needs sibling checkouts `..\..\Module.Site` and `..\..\Platform` (MudTail's built bundles with Platform PR #168, the `uid2ApiBase` fix; without it the operator is never called), `node`, and a Chromium for Playwright.

```powershell
cd lab
npm install
npx playwright install chromium   # once, unless one is installed
./run-lab.ps1                      # writes the Site pages, then runs the tests (-Site, -Plugins to point elsewhere)
```

`node operator.mjs` starts the fake operator on a plain port for trying things by hand (Prebid only talks https, so the tests fulfil `https://uid2.lab.test` through the browser instead).

## What the 12 tests pin

- Sign-up with both boxes, then the mail link: the post asks the operator once, with the **hash** (never the address), Prebid holds the token and the `uidapi.com` ID, and nothing else leaves the browser.
- Before the mail link, with the ad-ID box unticked, after withdrawing the ad ID, after unsubscribing, with no `prebid.uid2` in the page config: the operator is never asked, and withdrawing or unsubscribing deletes the stored token.
- A failed sign-up leaves no record. A down operator, an undecryptable answer and an opt-out answer leave the page and its ad slot working, with no ID.
- TCF non-personalised: Prebid runs without the ID. TCF personalised: see finding 2.
- The pages run under their real CSP, Arabic page is RTL.

## Findings so far

1. **Fixed (Platform #168):** `prebid.uid2.baseUrl` was passed to Prebid as `baseUrl`; the module reads `uid2ApiBase`, so the setting was ignored and every call went to `prod.uidapi.com`.
2. **Open, by design of Prebid's module:** where GDPR applies (a TCF string with `gdprApplies: true`) `uid2IdSystem` logs "UID2 is not intended for use where GDPR applies" and does nothing, even with personalised consent. MudTail still hands it the hash. In the EU the ad ID does not work with UID2 (EUID is the operator for that); the lab pins today's behaviour. A product decision.

## Not covered

The real UID2 operator (keys, subscription checks, token refresh and expiry), a real auction and bidders, GPT, a real CMP, the real Audience API behind the Site forwarder, other browsers (Chromium only).
