// The lab's "site": one origin (as on a real publication, so the sign-up pages and the post share localStorage) serving
//   /newsletter…       the REAL pages Module.Site renders (dumped by Module.Site's AudiencePageDump test), with their real CSP
//   /_audience/…       a FAKE of Module.Audience's public API, as much of it as the pages call (see the contract in Module.Audience)
//   /post              a publisher page: MudTail's ads site plugin + one ad slot + the ads config (Prebid with prebid.uid2)
//   /mudtail/…         MudTail's REAL built bundles (mudtail.ads.site.js, mudtail.prebid.js)
// The fake Audience is NOT the real module: its own tests cover the real one. It keeps the contract the pages rely on:
//   POST subscribe → 202 | GET confirm?token → 200 {newsletter, adId, wordingVersion} | POST unsubscribe|withdraw-ad-id?token → 204.
import { createServer } from 'node:http';
import { readFile } from 'node:fs/promises';
import { join, resolve } from 'node:path';

const here = new URL('.', import.meta.url).pathname.replace(/^\/([A-Za-z]:)/, '$1');
export const PAGES_DIR = resolve(process.env.SITE_LAB_PAGES_DIR ?? join(here, 'pages'));
export const MUDTAIL_DIR = resolve(process.env.MUDTAIL_PLUGINS_DIR ?? join(here, '..', '..', 'Platform', 'modules', 'client', 'UI.MudTail', 'wwwroot', 'js', 'plugins'));

export const WORDING_VERSION = 'v-test';

export function postPage({ uid2 }) {
  const config = {
    enabled: true,
    gpt: { networkCode: '1234567' },
    slots: [{ id: 'top', type: 'top-banner', adUnit: '/1234567/lab/top', sizes: [{ minWidth: 0, sizes: [[320, 50]] }] }],
    prebid: {
      enabled: true, timeoutMs: 800, failsafeMs: 1500, currency: 'USD',
      priceGranularity: { buckets: [{ max: 20, increment: 0.1 }] },
      bidders: [{ code: 'labbidder', mode: 'browser', params: { 'top-banner': { placement: 'lab' } } }],
      uid2,
    },
  };
  return `<!doctype html><html lang="en"><head><meta charset="utf-8"><title>A post</title></head><body><h1>A post</h1>
<div class="mud-ad" data-mud="ad-slot" data-ad-id="top"></div>
<script type="application/json" id="mud-ads-config">${JSON.stringify(config)}</script>
<script type="module" src="/mudtail/mudtail.ads.site.js"></script></body></html>`;
}

/** A minimal googletag: every call is a no-op that returns itself; queued commands run at once. */
export const GPT_STUB = `(function(){var q=(window.googletag&&window.googletag.cmd)||[];
function make(){var f=function(){return api;};var api=new Proxy(f,{get:function(t,k){if(k==='cmd')return{push:function(fn){try{fn();}catch(e){console.error(e);}return 1;}};if(k==='then'||typeof k==='symbol')return undefined;return api;},apply:function(){return api;}});return api;}
window.googletag=make();q.forEach(function(fn){try{fn();}catch(e){console.error(e);}});})();`;

export function createSite({ uid2 }) {
  const state = {
    subscribed: [],     // what the fake Audience received: { adId, wordingVersion } (it never keeps the address)
    confirmed: 0, unsubscribed: 0, withdrawn: 0,
    nextConfirmAdId: false,
    fail: null,         // a status code to answer every API call with
    uid2,
  };

  async function file(res, path, type, headers = {}) {
    try {
      res.writeHead(200, { 'Content-Type': type, ...headers });
      res.end(await readFile(path));
    } catch { res.writeHead(404); res.end('missing ' + path); }
  }

  const server = createServer(async (req, res) => {
    const url = new URL(req.url, 'http://x');
    const p = url.pathname;
    if (p.startsWith('/_audience/')) {
      const chunks = []; for await (const c of req) chunks.push(c);
      const body = chunks.length ? JSON.parse(Buffer.concat(chunks).toString('utf8')) : null;
      const route = p.slice('/_audience/'.length);
      if (state.fail) { res.writeHead(state.fail); res.end(); return; }
      if (req.method === 'POST' && route === 'subscribe') {
        if (body?.wordingVersion !== WORDING_VERSION) { res.writeHead(409); res.end(); return; }
        state.subscribed.push({ adId: body.adId === true, wordingVersion: body.wordingVersion, hasEmail: typeof body.email === 'string' });
        state.nextConfirmAdId = body.adId === true;
        res.writeHead(202); res.end(); return;
      }
      if (req.method === 'GET' && route === 'confirm') {
        state.confirmed += 1;
        res.writeHead(200, { 'Content-Type': 'application/json' });
        res.end(JSON.stringify({ newsletter: true, adId: state.nextConfirmAdId, wordingVersion: WORDING_VERSION })); return;
      }
      if (req.method === 'POST' && route === 'unsubscribe') { state.unsubscribed += 1; res.writeHead(204); res.end(); return; }
      if (req.method === 'POST' && route === 'withdraw-ad-id') { state.withdrawn += 1; res.writeHead(204); res.end(); return; }
      res.writeHead(404); res.end(); return;
    }
    if (p === '/newsletter' || p.startsWith('/newsletter/') || p === '/ar/newsletter') {
      const name = p === '/ar/newsletter' ? 'signup-ar' : p === '/newsletter' ? 'signup-en' : p.slice('/newsletter/'.length);
      let csp = '';
      try { csp = (await readFile(join(PAGES_DIR, name + '.csp.txt'), 'utf8')).trim(); } catch { /* 404 below */ }
      return file(res, join(PAGES_DIR, name + '.html'), 'text/html; charset=utf-8', { 'Content-Security-Policy': csp, 'Cache-Control': 'no-store', 'Referrer-Policy': 'no-referrer' });
    }
    if (p === '/post') { res.writeHead(200, { 'Content-Type': 'text/html; charset=utf-8' }); res.end(postPage({ uid2: state.uid2 })); return; }
    if (p.startsWith('/mudtail/') && /^[\w.-]+$/.test(p.slice(9))) return file(res, join(MUDTAIL_DIR, p.slice(9)), 'text/javascript; charset=utf-8');
    res.writeHead(404); res.end();
  });

  return {
    state,
    start: () => new Promise((ok) => server.listen(0, '127.0.0.1', () => ok(`http://127.0.0.1:${server.address().port}`))),
    stop: () => new Promise((ok) => server.close(ok)),
  };
}
