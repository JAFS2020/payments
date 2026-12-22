/**
 * Protects the payments that wait on the device. It only uses standard
 * algorithms of the Web Crypto API, and the keys cannot be exported.
 *
 * - AES-256-GCM hides each saved payment.
 * - ECDSA P-256 proves which device made it and that nobody changed it.
 * - The place in the chain and the fingerprint of the previous one reveal gaps.
 */
const SIGNING = { name: 'ECDSA', namedCurve: 'P-256' };
const SIGNATURE = { name: 'ECDSA', hash: 'SHA-256' };
const ENCRYPTION = { name: 'AES-GCM', length: 256 };
const FIRST_LINK = 'start';

const toBytes = (text) => new TextEncoder().encode(text);
const toHex = (buffer) =>
  Array.from(new Uint8Array(buffer), (byte) => byte.toString(16).padStart(2, '0')).join('');
const toBase64 = (buffer) => btoa(String.fromCharCode(...new Uint8Array(buffer)));
const fromBase64 = (text) => Uint8Array.from(atob(text), (letter) => letter.charCodeAt(0));
const fingerprint = async (text) => toHex(await crypto.subtle.digest('SHA-256', toBytes(text)));

/** Must match PaymentRequest.ToSignedText in C#. */
const signedText = ({ sequence, previous, key, cents, method, atMs, offline }) =>
  ['payment-v1', sequence, previous, key, cents, method, atMs, offline ? 'offline' : 'online'].join(
    '|',
  );

export async function openVault(store) {
  let device = await store.get('device');
  if (!device) {
    const signing = await crypto.subtle.generateKey(SIGNING, false, ['sign', 'verify']);
    const secret = await crypto.subtle.generateKey(ENCRYPTION, false, ['encrypt', 'decrypt']);
    device = { signing, secret, sequence: 0, link: FIRST_LINK };
    await store.putAll([['device', device]]);
  }
  const publicKey = toBase64(await crypto.subtle.exportKey('spki', device.signing.publicKey));
  const id = (await fingerprint(publicKey)).slice(0, 16);
  let turn = Promise.resolve();

  const seal = async (sale, role) => {
    const request = {
      ...sale,
      sequence: device.sequence + 1,
      previous: device.link,
      key: crypto.randomUUID(),
    };
    const text = signedText(request);
    const signature = toBase64(
      await crypto.subtle.sign(SIGNATURE, device.signing.privateKey, toBytes(text)),
    );
    const sealed = { role, payment: { device: id, request, signature } };
    const iv = crypto.getRandomValues(new Uint8Array(12));
    const data = await crypto.subtle.encrypt(
      { name: 'AES-GCM', iv, additionalData: toBytes(`${request.sequence}`) },
      device.secret,
      toBytes(JSON.stringify(sealed)),
    );
    const next = {
      ...device,
      sequence: request.sequence,
      link: await fingerprint(`${text}|${signature}`),
    };
    // Saved together: a payment never exists without its place in the chain.
    await store.putAll([
      ['device', next],
      [`payment:${request.sequence}`, { sequence: request.sequence, iv, data }],
    ]);
    device = next;
    return sealed;
  };

  const unseal = async ({ sequence, iv, data }) => {
    const plain = await crypto.subtle.decrypt(
      { name: 'AES-GCM', iv, additionalData: toBytes(`${sequence}`) },
      device.secret,
      data,
    );
    return JSON.parse(new TextDecoder().decode(plain));
  };

  return {
    getPublicKey: () => publicKey,
    /** One at a time, or two payments could take the same place. */
    seal(sale, role) {
      const next = turn.then(() => seal(JSON.parse(sale), role));
      turn = next.catch(() => {});
      return next.then(JSON.stringify);
    },
    async getWaiting() {
      const saved = await store.all('payment:');
      saved.sort((a, b) => a.sequence - b.sequence);
      return JSON.stringify(await Promise.all(saved.map(unseal)));
    },
    forget: (sequence) => store.remove(`payment:${sequence}`),
    /** What someone who copies the storage would see. */
    async steal() {
      const [first] = await store.all('payment:');
      return first ? toHex(first.data) : '';
    },
  };
}

export async function isValid(publicKey, text, signature) {
  try {
    const key = await crypto.subtle.importKey('spki', fromBase64(publicKey), SIGNING, false, [
      'verify',
    ]);
    return await crypto.subtle.verify(SIGNATURE, key, fromBase64(signature), toBytes(text));
  } catch {
    return false;
  }
}
