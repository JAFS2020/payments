/** The only door between the C# code and the browser. */
import { deviceStore, memoryStore } from './store.js';
import { isValid, openVault } from './vault.js';

const NAME = 'cauce-payments';
const BANK = 'bank';

export { isValid };
let store;

export async function open() {
  store = await deviceStore(NAME);
  return openVault(store);
}

/** A device with no memory, to attack it without touching the real one. */
export const openTrialVault = () => openVault(memoryStore());

export const loadBank = async () => (await store.get(BANK)) ?? null;
export const saveBank = (state) => store.putAll([[BANK, state]]);

export async function startOver() {
  await store.clear();
  location.reload();
}

export const isOnline = () => navigator.onLine;
export const getScenario = () => new URLSearchParams(location.search).get('scenario');

/**
 * Two tabs would write over each other, so only one of them has the register.
 * @returns {Promise<boolean>} whether this tab has it
 */
export async function takeRegister(app, steal) {
  if (!navigator.locks) return true;
  // After a reload, the browser may need a moment to free the previous turn.
  for (let attempt = 0; attempt < 5; attempt++) {
    if (await requestTurn(app, steal)) return true;
    await new Promise((resolve) => setTimeout(resolve, 120));
  }
  return false;
}

function requestTurn(app, steal) {
  return new Promise((resolve) => {
    navigator.locks
      .request(NAME, steal ? { steal } : { ifAvailable: true }, (lock) => {
        resolve(!!lock);
        return lock && new Promise(() => {});
      })
      .catch(() => app.invokeMethodAsync('RegisterTaken'));
  });
}

export async function useHere(app) {
  await takeRegister(app, true);
  location.reload();
}

/**
 * Sends a real request, visible in the developer tools. The service worker hands
 * it to the C# router of this page. Without one, the router is called directly.
 */
export async function send(app, method, path, role, body) {
  if (!navigator.serviceWorker?.controller) {
    return app.invokeMethodAsync('Answer', method, path, role, body);
  }
  try {
    const response = await fetch(`.${path}`, {
      method,
      body,
      headers: { 'X-Demo-Role': role, ...(body && { 'Content-Type': 'application/json' }) },
    });
    return { status: response.status, body: await response.text() };
  } catch {
    return { status: 0, body: '' };
  }
}

/** Must be ready before the first request, or the service worker waits for nobody. */
export function answerRequests(app) {
  const workers = navigator.serviceWorker;
  workers?.addEventListener('message', async ({ data, ports: [port] }) => {
    if (data?.type !== 'request') return;
    port.postMessage(
      await app.invokeMethodAsync('Answer', data.method, data.path, data.role, data.body),
    );
  });
  workers?.startMessages();
}

export async function start(app) {
  addEventListener('online', () => app.invokeMethodAsync('ConnectionChanged', true));
  addEventListener('offline', () => app.invokeMethodAsync('ConnectionChanged', false));
  addEventListener('keydown', (event) => {
    if (event.ctrlKey || event.metaKey || event.altKey) return;
    if (event.target.closest('input, [role=radiogroup]')) return;
    if (event.key === 'Enter' && event.target.closest('button, a, summary')) return;
    if (!/^(\d|Enter|Backspace)$/.test(event.key)) return;
    app.invokeMethodAsync('KeyPressed', event.key);
  });
  await startServiceWorker(app).catch(() => {});
}

let waitingWorker;

async function startServiceWorker(app) {
  const workers = navigator.serviceWorker;
  if (!workers) return;
  const registration = await workers.register('service-worker.js', { updateViaCache: 'none' });
  const announce = () => {
    waitingWorker = registration.waiting;
    if (waitingWorker && workers.controller) app.invokeMethodAsync('UpdateReady');
  };
  announce();
  registration.addEventListener('updatefound', () =>
    registration.installing?.addEventListener('statechange', announce),
  );
}

export function update() {
  navigator.serviceWorker.addEventListener('controllerchange', () => location.reload());
  waitingWorker?.postMessage('activate');
}
