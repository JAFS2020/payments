import { expect, test } from '@playwright/test';

const open = (page) =>
  expect(page.getByRole('switch', { name: 'Internet' })).toBeVisible({ timeout: 30_000 });

/** Real use of memory, after the browser has thrown away what nobody needs. */
async function measure(page, session) {
  await session.send('HeapProfiler.collectGarbage');
  const { metrics } = await session.send('Performance.getMetrics');
  const read = (name) => metrics.find((metric) => metric.name === name).value;
  return {
    heapMb: read('JSHeapUsedSize') / 2 ** 20,
    nodes: read('Nodes'),
    listeners: read('JSEventListeners'),
    documents: read('Documents'),
    wasmMb: await page.evaluate(
      () => globalThis.getDotnetRuntime(0).Module.HEAPU8.length / 2 ** 20,
    ),
    caches: await page.evaluate(async () => (await caches.keys()).length),
    savedPayments: await page.evaluate(
      () =>
        new Promise((resolve) => {
          indexedDB.open('cauce-payments').onsuccess = ({ target: { result: database } }) => {
            database.transaction('items').objectStore('items').count().onsuccess = ({ target }) => {
              database.close();
              resolve(target.result);
            };
          };
        }),
    ),
  };
}

test('changing screens many times does not pile up memory', async ({ page }, info) => {
  test.skip(info.project.name !== 'desktop', 'One engine is enough.');
  test.setTimeout(180_000);
  await page.emulateMedia({ reducedMotion: 'reduce' });
  await page.goto('./');
  await open(page);
  const session = await page.context().newCDPSession(page);
  await session.send('Performance.enable');
  const tour = async (times) => {
    for (let i = 0; i < times; i++) {
      for (const name of [/History/, 'Close the day', 'Charge'])
        await page.getByRole('link', { name }).click();
      await page.getByRole('button', { name: 'Charge it twice' }).click();
      await page.keyboard.press('5');
      await page.keyboard.press('Backspace');
    }
  };
  await tour(15);
  const before = await measure(page, session);
  await tour(60);
  const after = await measure(page, session);
  console.log(JSON.stringify({ before, after }));

  expect(after.heapMb - before.heapMb).toBeLessThan(2);
  expect(after.nodes - before.nodes).toBeLessThan(300);
  expect(after.listeners - before.listeners).toBeLessThan(20);
  expect(after.wasmMb - before.wasmMb).toBeLessThan(8);
});

test('reloading again and again loses nothing and piles up nothing', async ({ page }, info) => {
  test.skip(info.project.name !== 'desktop', 'One engine is enough.');
  test.setTimeout(180_000);
  await page.goto('./');
  await open(page);
  const session = await page.context().newCDPSession(page);
  await session.send('Performance.enable');
  await page.waitForFunction(() => navigator.serviceWorker.controller);
  await page.reload();
  await open(page);
  const before = await measure(page, session);
  for (let i = 0; i < 15; i++) {
    // Cuts the page at a different moment each time, also in the middle of a payment.
    await page.keyboard.press('7');
    await page.keyboard.press('Enter');
    await page.waitForTimeout(i * 40);
    await page.reload();
    await open(page);
  }
  await expect(page.getByText('0 waiting')).toBeVisible({ timeout: 20_000 });
  const after = await measure(page, session);
  console.log(JSON.stringify({ before, after }));

  expect(after.documents).toBeLessThanOrEqual(before.documents + 1);
  expect(after.heapMb - before.heapMb).toBeLessThan(2);
  expect(after.wasmMb).toBeLessThanOrEqual(before.wasmMb + 4);
  expect(after.caches).toBe(1);
  expect(after.savedPayments).toBe(2);

  await page.getByRole('link', { name: /History/ }).click();
  const numbers = await page.locator('.rows button > span:first-child').allTextContents();
  expect(new Set(numbers).size).toBe(numbers.length);
});
