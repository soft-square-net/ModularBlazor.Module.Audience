// A fake UID2 operator: the one endpoint Prebid's uid2IdSystem calls with client-side token generation (CSTG),
// POST {baseUrl}/v2/token/client-generate, with the real protocol, so the real Prebid build is what is under test:
//   request   { payload, iv, public_key, timestamp, subscription_id }, all base64 except the timestamp
//             payload = AES-GCM(key, iv, aad = JSON.stringify([timestamp])) of JSON { email_hash }
//             key     = ECDH(P-256, client public key, the operator's private key), used as the AES-256 key
//   response  base64( iv(12) || AES-GCM(key, iv, no aad) of JSON { status: 'success', body: identity } )
// It is NOT the real operator: no token is valid anywhere, no subscription or origin is checked beyond the subscription id
// the lab expects, and opt-outs are a list the lab fills. Its job is to prove what leaves the browser (a hash, never an email)
// and what Prebid does with the answer.
import { createCipheriv, createDecipheriv, createHash, randomBytes, createPublicKey, diffieHellman, generateKeyPairSync } from 'node:crypto';
import { createServer } from 'node:http';

export const SUBSCRIPTION_ID = 'lab-subscription';

export function createOperator({ subscriptionId = SUBSCRIPTION_ID } = {}) {
  const { publicKey, privateKey } = generateKeyPairSync('ec', { namedCurve: 'prime256v1' });
  const spki = publicKey.export({ type: 'spki', format: 'der' });
  const state = {
    /** the key Prebid is configured with ("UID2-X-L-" + base64 of the SPKI public key, as the operator hands it out) */
    serverPublicKey: 'UID2-X-L-' + spki.toString('base64'),
    subscriptionId,
    requests: [],            // what arrived: { emailHash, phoneHash, bodyHadEmail, at }
    optedOut: new Set(),     // email hashes (base64) the operator answers with "optout"
    mode: 'ok',              // 'ok' | 'down' (HTTP 500) | 'badkey' (an answer that cannot be decrypted)
    issued: 0,
  };

  function tokenFor(hash) {
    state.issued += 1;
    const advertising = 'lab-uid2-' + createHash('sha256').update(hash).digest('base64url').slice(0, 24) + '-' + state.issued;
    const now = Date.now();
    return {
      advertising_token: advertising,
      user_token: advertising,
      refresh_token: 'lab-refresh-' + state.issued,
      identity_expires: now + 3_600_000,
      refresh_from: now + 1_800_000,
      refresh_expires: now + 86_400_000,
      refresh_response_key: randomBytes(32).toString('base64'),
    };
  }

  /** @returns {{status:number, headers:Record<string,string>, body:string}} */
  function handle({ method, path, body }) {
    const cors = { 'Access-Control-Allow-Origin': '*', 'Access-Control-Allow-Headers': '*', 'Access-Control-Allow-Methods': 'POST, OPTIONS' };
    if (method === 'OPTIONS') return { status: 204, headers: cors, body: '' };
    if (method !== 'POST' || path !== '/v2/token/client-generate') return { status: 404, headers: cors, body: 'not found' };
    if (state.mode === 'down') return { status: 500, headers: cors, body: 'operator down' };
    let request;
    try { request = JSON.parse(body); } catch { return { status: 400, headers: cors, body: JSON.stringify({ status: 'client_error', message: 'bad json' }) }; }
    if (request.subscription_id !== subscriptionId) return { status: 400, headers: cors, body: JSON.stringify({ status: 'client_error', message: 'unknown subscription' }) };

    let key, plain;
    try {
      const client = createPublicKey({ key: Buffer.from(request.public_key, 'base64'), format: 'der', type: 'spki' });
      key = diffieHellman({ privateKey, publicKey: client });
      const sealed = Buffer.from(request.payload, 'base64');
      const decipher = createDecipheriv('aes-256-gcm', key, Buffer.from(request.iv, 'base64'));
      decipher.setAAD(Buffer.from(JSON.stringify([request.timestamp])));
      decipher.setAuthTag(sealed.subarray(sealed.length - 16));
      plain = JSON.parse(Buffer.concat([decipher.update(sealed.subarray(0, sealed.length - 16)), decipher.final()]).toString('utf8'));
    } catch {
      return { status: 400, headers: cors, body: JSON.stringify({ status: 'client_error', message: 'cannot decrypt' }) };
    }
    state.requests.push({ emailHash: plain.email_hash ?? null, phoneHash: plain.phone_hash ?? null, bodyHadEmail: 'email' in plain, at: Date.now() });

    const answer = plain.email_hash && state.optedOut.has(plain.email_hash)
      ? { status: 'optout' }
      : { status: 'success', body: tokenFor(plain.email_hash ?? plain.phone_hash ?? '') };
    const iv = randomBytes(12);
    const useKey = state.mode === 'badkey' ? randomBytes(32) : key;
    const cipher = createCipheriv('aes-256-gcm', useKey, iv);
    const sealed = Buffer.concat([cipher.update(JSON.stringify(answer), 'utf8'), cipher.final(), cipher.getAuthTag()]);
    return { status: 200, headers: { ...cors, 'Content-Type': 'text/plain' }, body: Buffer.concat([iv, sealed]).toString('base64') };
  }

  return { state, handle };
}

/** The operator on a real port (for trying the lab by hand; the tests call handle() through the browser's request interception). */
export function listen(operator, port = 0) {
  return new Promise((resolve) => {
    const server = createServer((req, res) => {
      const chunks = [];
      req.on('data', (c) => chunks.push(c));
      req.on('end', () => {
        const r = operator.handle({ method: req.method, path: new URL(req.url, 'http://x').pathname, body: Buffer.concat(chunks).toString('utf8') });
        res.writeHead(r.status, r.headers);
        res.end(r.body);
      });
    });
    server.listen(port, '127.0.0.1', () => resolve(server));
  });
}

if (process.argv[1] && import.meta.url.endsWith(process.argv[1].replaceAll('\\', '/').split('/').pop())) {
  const operator = createOperator();
  const server = await listen(operator, 5190);
  console.log(`Fake UID2 operator on http://127.0.0.1:${server.address().port} (plain http: Prebid wants https, so the lab fulfils https://uid2.lab.test through the browser instead)`);
  console.log(`serverPublicKey: ${operator.state.serverPublicKey}\nsubscriptionId: ${operator.state.subscriptionId}`);
}
