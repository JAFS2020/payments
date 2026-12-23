/**
 * Keeps a full copy of the page, so it opens without internet, and answers the
 * requests to the API with the C# code of the page that made them.
 */
self.importScripts('./service-worker-assets.js');

const PREFIX = 'cauce-payments-';
const CACHE = PREFIX + self.assetsManifest.version;
const HOME = new URL('./', self.location).href;
const API = new URL('./api/', self.location).pathname;
const ANSWER_LIMIT_MS = 10_000;
const FILES = /\.(wasm|js|json|css|woff2|html|svg|dat)$/;
const LEFT_OUT = /^service-worker/;

self.addEventListener('install', (event) => event.waitUntil(save()));
self.addEventListener('activate', (event) => event.waitUntil(cleanAndControl()));
self.addEventListener('message', ({ data, origin }) => {
  if (origin === self.location.origin && data === 'activate') self.skipWaiting();
});
self.addEventListener('fetch', (event) => {
  const { pathname, origin } = new URL(event.request.url);
  if (origin !== self.location.origin) return;
  if (pathname.startsWith(API)) event.respondWith(askPage(event));
  else if (event.request.method === 'GET') event.respondWith(fromCopy(event.request));
});

/** The browser compares each file with its hash, so a changed file is never kept. */
async function save() {
  const requests = self.assetsManifest.assets
    .filter(({ url }) => FILES.test(url) && !LEFT_OUT.test(url))
    .map(({ url, hash }) => new Request(url, { integrity: hash, cache: 'no-cache' }));
  await (await caches.open(CACHE)).addAll(requests);
}

/** Other systems share this address, so only copies of this one are removed. */
async function cleanAndControl() {
  const names = await caches.keys();
  await Promise.all(
    names
      .filter((name) => name.startsWith(PREFIX) && name !== CACHE)
      .map((name) => caches.delete(name)),
  );
  await self.clients.claim();
}

async function fromCopy(request) {
  const copy = await caches.open(CACHE);
  const found = await copy.match(request.mode === 'navigate' ? `${HOME}index.html` : request);
  return found ?? fetch(request);
}

async function askPage({ request, clientId }) {
  const page = await self.clients.get(clientId);
  if (!page) return reply({ status: 503, body: '{"status":503,"title":"Open the page first."}' });
  const message = {
    type: 'request',
    method: request.method,
    path: new URL(request.url).pathname.slice(new URL(HOME).pathname.length - 1),
    role: request.headers.get('X-Demo-Role'),
    body: request.method === 'GET' ? null : await request.text(),
  };
  return reply(
    await new Promise((resolve) => {
      const { port1, port2 } = new MessageChannel();
      setTimeout(
        () => resolve({ status: 504, body: '{"status":504,"title":"No answer."}' }),
        ANSWER_LIMIT_MS,
      );
      port1.onmessage = ({ data }) => resolve(data);
      page.postMessage(message, [port2]);
    }),
  );
}

const reply = ({ status, body }) =>
  new Response(body, {
    status,
    headers: {
      'Content-Type': 'application/json',
      'Cache-Control': 'no-store',
      'X-Simulated': 'Answered by C# in this browser',
    },
  });
