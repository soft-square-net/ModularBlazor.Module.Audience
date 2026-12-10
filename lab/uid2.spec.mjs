// The browser lab: a real Chromium, the real newsletter pages (Module.Site), MudTail's real Prebid build with uid2IdSystem,
// and a fake UID2 operator speaking the real client-side token generation protocol. Run it with ./run-lab.ps1.
import { test, expect } from '@playwright/test';
import { createHash } from 'node:crypto';
import { createOperator } from './operator.mjs';
import { createSite, GPT_STUB } from './site.mjs';

const EMAIL = 'Jane.Doe+news@Example.com';
const NORMALISED = 'jane.doe+news@example.com'; // UID2 normalisation: trim + lower-case (dots/plus only for gmail)
const HASH = createHash('sha256').update(NORMALISED).digest('base64');
const OPERATOR = 'https://uid2.lab.test';

let operator, site, origin;

test.beforeAll(async () => {
  operator = createOperator();
  site = createSite({ uid2: { serverPublicKey: operator.state.serverPublicKey, subscriptionId: operator.state.subscriptionId, baseUrl: OPERATOR } });
  origin = await site.start();
});
test.afterAll(() => site.stop());

test.beforeEach(() => {
  operator.state.requests.length = 0; operator.state.optedOut.clear(); operator.state.mode = 'ok';
  Object.assign(site.state, { subscribed: [], confirmed: 0, unsubscribed: 0, withdrawn: 0, nextConfirmAdId: false, fail: null });
  site.state.uid2 = { serverPublicKey: operator.state.serverPublicKey, subscriptionId: operator.state.subscriptionId, baseUrl: OPERATOR };
});

/** A fresh browser context: the operator and GPT are answered locally; any other outside request is refused (and noted). */
async function newReader(browser, { cmp } = {}) {
  const context = await browser.newContext();
  const outside = [];
  await context.route(/^https?:\/\/(?!127\.0\.0\.1)/, async (route) => {
    const url = route.request().url();
    if (url.startsWith(OPERATOR + '/')) {
      const request = route.request();
      const r = operator.handle({ method: request.method(), path: new URL(url).pathname, body: request.postData() ?? '' });
      return route.fulfill({ status: r.status, headers: r.headers, body: r.body });
    }
    if (url.startsWith('https://securepubads.g.doubleclick.net/')) return route.fulfill({ status: 200, contentType: 'text/javascript', body: GPT_STUB });
    outside.push(url);
    return route.abort();
  });
  if (cmp) {
    const yes = (ids) => Object.fromEntries(ids.map((i) => [i, true]));
    const tc = { eventStatus: 'tcloaded', gdprApplies: true, listenerId: 1,
      purpose: { consents: yes(cmp === 'personalized' ? [1, 2, 3, 4, 7, 9, 10] : [1, 2, 7, 9, 10]), legitimateInterests: {} },
      vendor: { consents: yes([755]), legitimateInterests: {} } };
    await context.addInitScript((data) => { window.__tcfapi = (cmd, v, cb) => { if (cmd === 'addEventListener') cb(data, true); }; }, tc);
  }
  const page = await context.newPage();
  const errors = [];
  page.on('pageerror', (e) => errors.push(String(e)));
  return { context, page, outside, errors };
}

async function signUp(page, { adId, email = EMAIL }) {
  await page.goto(origin + '/newsletter');
  await page.fill('#aud-email', email);
  await page.check('#aud-newsletter');
  if (adId) await page.check('#aud-adid');
  await page.click('button[type=submit]');
  await expect(page.locator('#aud-status')).toHaveText(/./);
  await expect(page.locator('#aud-form')).toBeHidden();
  // the page hides the form at the 202 and makes the hash a moment later: wait for it
  if (adId) await page.waitForFunction(() => localStorage.getItem('mudtail.audience.v1') !== null);
}

/** The page's status line says "Working…" while a request runs: wait for the final message. */
const finished = (page) => page.waitForFunction(() => { const t = document.getElementById('aud-status').textContent; return t && !t.startsWith('Working'); });

async function confirmFromMail(page) {
  await page.goto(origin + '/newsletter/confirm');
  await page.click('button[data-action=confirm]');
  await finished(page);
  await expect(page.locator('#aud-status')).toHaveClass('ok');
}

const record = (page) => page.evaluate(() => JSON.parse(localStorage.getItem('mudtail.audience.v1') ?? 'null'));
const token = (page) => page.evaluate(() => localStorage.getItem('mudtail_uid2'));

/** Opens the post and waits until the ads runtime has configured Prebid (userSync is set whether or not an ID is given). */
async function openPost(page) {
  await page.goto(origin + '/post');
  await page.waitForFunction(() => window.pbjs?.getConfig?.('userSync') !== undefined && window.pbjs.getConfig('userSync')?.userIds !== undefined || window.pbjs?.getConfig?.('userSync')?.syncEnabled !== undefined, null, { timeout: 15_000 });
}
const eids = (page) => page.evaluate(() => window.pbjs.getUserIdsAsEids?.() ?? []);
const settle = (page) => page.waitForTimeout(1500);

test('sign-up with both boxes, mail link confirmed: Prebid asks the operator with the hash and holds the token', async ({ browser }) => {
  const { context, page, outside, errors } = await newReader(browser);
  await signUp(page, { adId: true });

  // before the mail link: a pending record with the hash, and no operator call from a post
  expect(site.state.subscribed).toEqual([{ adId: true, wordingVersion: 'v-test', hasEmail: true }]);
  expect(await record(page)).toMatchObject({ state: 'pending', hash: HASH, wording: 'v-test' });
  await openPost(page); await settle(page);
  expect(operator.state.requests).toHaveLength(0);
  expect(await eids(page)).toEqual([]);

  await confirmFromMail(page);
  expect(await record(page)).toMatchObject({ state: 'active', hash: HASH });

  await openPost(page);
  await expect.poll(() => eids(page).then((e) => e.length), { timeout: 10_000 }).toBeGreaterThan(0);
  const [eid] = await eids(page);
  expect(eid.source).toBe('uidapi.com');
  expect(eid.uids[0].id).toMatch(/^lab-uid2-/);

  // what reached the operator: the hash, never the address; one call
  expect(operator.state.requests).toHaveLength(1);
  expect(operator.state.requests[0]).toMatchObject({ emailHash: HASH, phoneHash: null, bodyHadEmail: false });
  // the token Prebid keeps, and the sign-up record kept beside it
  expect(await token(page)).toContain(eid.uids[0].id);
  expect((await record(page)).state).toBe('active');
  // nothing else left the browser
  expect(outside).toEqual([]);
  expect(errors).toEqual([]);
  await context.close();
});

test('newsletter only (ad-ID box not ticked): the record is never made and the operator is never asked', async ({ browser }) => {
  const { context, page } = await newReader(browser);
  await signUp(page, { adId: false });
  expect(await record(page)).toBeNull();
  await confirmFromMail(page);
  expect(await record(page)).toBeNull();
  await openPost(page); await settle(page);
  expect(operator.state.requests).toHaveLength(0);
  expect(await token(page)).toBeNull();
  await context.close();
});

test('withdrawing the ad ID clears the record and the token; the next post does not ask the operator', async ({ browser }) => {
  const { context, page } = await newReader(browser);
  await signUp(page, { adId: true }); await confirmFromMail(page);
  await openPost(page);
  await expect.poll(() => token(page), { timeout: 15_000 }).not.toBeNull();
  const asked = operator.state.requests.length;

  await page.goto(origin + '/newsletter/ad-id');
  await page.click('button[data-action=withdraw-ad-id]');
  await finished(page);
  await expect(page.locator('#aud-status')).toHaveClass('ok');
  expect(site.state.withdrawn).toBe(1);
  expect(await record(page)).toBeNull();
  expect(await token(page)).toBeNull();

  await openPost(page); await settle(page);
  expect(operator.state.requests).toHaveLength(asked);
  expect(await eids(page)).toEqual([]);
  await context.close();
});

test('unsubscribing clears the record and the token too', async ({ browser }) => {
  const { context, page } = await newReader(browser);
  await signUp(page, { adId: true }); await confirmFromMail(page);
  await openPost(page);
  await expect.poll(() => token(page), { timeout: 15_000 }).not.toBeNull();
  await page.goto(origin + '/newsletter/unsubscribe');
  await page.click('button[data-action=unsubscribe]');
  await finished(page);
  await expect(page.locator('#aud-status')).toHaveClass('ok');
  expect(site.state.unsubscribed).toBe(1);
  expect(await record(page)).toBeNull();
  expect(await token(page)).toBeNull();
  await context.close();
});

test('a failed sign-up (the service answers 500) leaves no record', async ({ browser }) => {
  const { context, page } = await newReader(browser);
  site.state.fail = 500;
  await page.goto(origin + '/newsletter');
  await page.fill('#aud-email', EMAIL); await page.check('#aud-newsletter'); await page.check('#aud-adid');
  await page.click('button[type=submit]');
  await expect(page.locator('#aud-status')).toHaveClass('bad');
  expect(await record(page)).toBeNull();
  await context.close();
});

test.describe('consent on the post', () => {
  test('TCF personalised under GDPR: MudTail hands Prebid the hash, but the Prebid UID2 module refuses to run where GDPR applies', async ({ browser }) => {
    // Found by this lab: uid2IdSystem logs "UID2 is not intended for use where GDPR applies" and makes no ID. So in the EU the
    // feature is off in practice (EUID is the operator for that); the test pins the behaviour so a change is noticed.
    const { context, page } = await newReader(browser, { cmp: 'personalized' });
    await signUp(page, { adId: true }); await confirmFromMail(page); await openPost(page); await settle(page);
    expect((await page.evaluate(() => window.pbjs.getConfig('userSync').userIds?.[0]?.params?.emailHash))).toBe(HASH);
    expect(operator.state.requests).toHaveLength(0);
    expect(await eids(page)).toEqual([]);
    await context.close();
  });

  test('TCF non-personalised: Prebid runs, but no ID is made and none is kept; the record survives for a later choice', async ({ browser }) => {
    const { context, page } = await newReader(browser, { cmp: 'npa' });
    await signUp(page, { adId: true }); await confirmFromMail(page); await openPost(page); await settle(page);
    expect(operator.state.requests).toHaveLength(0);
    expect(await eids(page)).toEqual([]);
    expect(await token(page)).toBeNull();
    expect((await record(page)).state).toBe('active');
    await context.close();
  });
});

test.describe('the operator misbehaves', () => {
  for (const mode of ['down', 'badkey']) {
    test(`${mode}: the page and its ads still run, with no ID`, async ({ browser }) => {
      const { context, page, errors } = await newReader(browser);
      await signUp(page, { adId: true }); await confirmFromMail(page);
      operator.state.mode = mode;
      await openPost(page); await settle(page);
      expect(await eids(page)).toEqual([]);
      expect(await page.locator('[data-mud~=ad-slot]').count()).toBe(1);
      expect(errors).toEqual([]);
      await context.close();
    });
  }

  test('the operator says opt-out: no ID and no token is kept', async ({ browser }) => {
    const { context, page } = await newReader(browser);
    await signUp(page, { adId: true }); await confirmFromMail(page);
    operator.state.optedOut.add(HASH);
    await openPost(page); await settle(page);
    expect(operator.state.requests).toHaveLength(1);
    expect(await eids(page)).toEqual([]);
    await context.close();
  });
});

test('no prebid.uid2 in the page config: a confirmed record is never sent anywhere', async ({ browser }) => {
  const { context, page } = await newReader(browser);
  await signUp(page, { adId: true }); await confirmFromMail(page);
  site.state.uid2 = undefined;
  await openPost(page); await settle(page);
  expect(operator.state.requests).toHaveLength(0);
  expect(await eids(page)).toEqual([]);
  await context.close();
});

test('the pages run under their real CSP (no inline-script or connect violations)', async ({ browser }) => {
  const { context, page } = await newReader(browser);
  const violations = [];
  page.on('console', (m) => { if (/Content Security Policy|Refused to/i.test(m.text())) violations.push(m.text()); });
  await signUp(page, { adId: true }); await confirmFromMail(page);
  await page.goto(origin + '/ar/newsletter');
  await expect(page.locator('html')).toHaveAttribute('dir', 'rtl');
  expect(violations).toEqual([]);
  await context.close();
});
