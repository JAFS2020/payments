import AxeBuilder from '@axe-core/playwright';
import { expect, test } from '@playwright/test';

test.beforeEach(async ({ page }) => {
  page.problems = [];
  page.on('pageerror', (error) => page.problems.push(error.message));
  page.on(
    'console',
    (message) => message.text().includes('Content Security') && page.problems.push(message.text()),
  );
});
test.afterEach(async ({ page }) => expect(page.problems).toEqual([]));

const open = async (page, address = './') => {
  await page.goto(address);
  await expect(page.getByRole('switch', { name: 'Internet' })).toBeVisible({ timeout: 30_000 });
  // The service worker answers the requests only after it takes control.
  await page.waitForFunction(() => navigator.serviceWorker.controller, null, { timeout: 30_000 });
};
const charge = async (page, digits) => {
  for (const digit of digits) await page.getByRole('button', { name: digit, exact: true }).click();
  await page.getByRole('button', { name: 'Pay', exact: true }).click();
};
const tickets = (page) =>
  page.getByRole('region', { name: 'Printed receipts' }).getByRole('listitem');
/** The newest receipt, so an older one cannot answer for it. */
const expectPaid = (page, amount, options) =>
  expect(tickets(page).first()).toHaveText(new RegExp(`${amount}.*PAID`, 's'), options);
const lcd = (page) => page.locator('.lcd .line');
const key = (page, role) => page.getByRole('radio', { name: role }).check({ force: true });

test('a payment is a real request answered by C#', async ({ page }) => {
  await open(page);
  const answer = page.waitForResponse(
    (response) =>
      response.url().endsWith('/payments/api/payments') && response.request().method() === 'POST',
  );
  await charge(page, '1500');
  expect((await answer).status()).toBe(201);
  expect((await answer).headers()['x-simulated']).toContain('C#');
  await expectPaid(page, '15.00');
});

test('it opens and sells with the network really cut, and sends later', async ({
  page,
  context,
}) => {
  await open(page);
  await context.setOffline(true);
  await page.reload();
  await expect(page.getByText('Unplugged', { exact: true })).toBeVisible({ timeout: 30_000 });
  await charge(page, '700');
  await charge(page, '800');
  await expect(page.getByText('2 waiting')).toBeVisible();

  await page.reload();
  await expect(page.getByText('2 waiting')).toBeVisible({ timeout: 30_000 });
  await context.setOffline(false);
  await expect(lcd(page)).toHaveText('2 payments sent in order, none twice.');
  await expect(tickets(page).filter({ hasText: 'WAITING' })).toHaveCount(0);
});

test('a silent bank loses nothing', async ({ page }) => {
  await open(page);
  await page.getByRole('switch', { name: 'Bank' }).click();
  await charge(page, '900');
  await expect(lcd(page)).toContainText('The bank is not answering');
  await expect(page.locator('.tape')).toContainText('503');
  await page.getByRole('switch', { name: 'Bank' }).click();
  await expectPaid(page, '9.00', { timeout: 10_000 });
});

test('the same payment twice is charged once', async ({ page }) => {
  await open(page);
  await charge(page, '900');
  await expectPaid(page, '9.00');
  await page.getByRole('button', { name: 'Send the last one again' }).click();
  await expect(lcd(page)).toHaveText('Already charged. Nothing was charged again.');
  await expect(tickets(page).first()).toContainText('DUPLICATE');
});

test('a cashier cannot return money and a supervisor can undo it', async ({ page }) => {
  await open(page, './#history');
  await page.getByRole('button', { name: /No. 5/ }).click();
  await page.getByRole('button', { name: 'Return all' }).click();
  await expect(lcd(page)).toHaveText('Ask a supervisor to return money.');
  await expect(page.locator('.tape')).toContainText('403');

  await page.getByRole('button', { name: 'Use the supervisor key' }).click();
  await page.getByRole('button', { name: 'Return all' }).click();
  await page.getByRole('button', { name: 'Undo' }).click();
  await expect(lcd(page)).toHaveText('Undone. Nothing happened.');

  await page.getByLabel('Or only a part').fill('20.50');
  await page.getByRole('button', { name: 'Return part' }).click();
  await expect(lcd(page)).toHaveText('Returned 20.50.', { timeout: 10_000 });
});

test('the log catches a changed past', async ({ page }) => {
  await open(page, './#history');
  await page.getByRole('button', { name: 'Open the log' }).click();
  await expect(page.locator('.verdict')).toContainText('Only supervisors and auditors');
  await key(page, 'Auditor');
  await page.getByRole('button', { name: 'Open the log' }).click();
  await expect(page.locator('.verdict')).toContainText('Nothing was changed');
  await page.getByRole('button', { name: 'Change the past' }).click();
  await expect(page.locator('.verdict')).toContainText(/Caught. Line \d+ was changed/);
});

test('a stolen device stops charging', async ({ page }) => {
  await open(page, './#history');
  await key(page, 'Supervisor');
  await page.getByRole('button', { name: /Block this device/ }).click();
  await page.getByRole('link', { name: 'Charge' }).click();
  await charge(page, '900');
  await expect(lcd(page)).toHaveText('This device is blocked. The payment is kept here.');
});

test('a missing note is noticed when the day closes', async ({ page }) => {
  await open(page, './#history');
  await key(page, 'Supervisor');
  await page.getByRole('button', { name: 'Approve' }).click();
  await expect(lcd(page)).toHaveText('Approved after a second look.', { timeout: 10_000 });
  await page.getByRole('link', { name: 'Close the day' }).click();
  await page.getByRole('button', { name: /Take one 100.00/ }).click();
  await page.getByRole('button', { name: 'Close the day' }).click();
  await expect(page.getByText('100.00 missing.')).toBeVisible();
});

test('every trick is caught', async ({ page }) => {
  await open(page);
  for (const [name, result] of [
    ['Read what is saved', 'All you get is noise.'],
    ['Change 120.00 to 1.00', 'POST /payments 401'],
    ['Charge it twice', 'First 201, second 409'],
    ['Hide one payment', 'got number 2: 409'],
  ]) {
    await page.getByRole('button', { name }).click();
    await expect(page.locator('.verdict')).toContainText(result);
  }
});

test('only one tab has the register', async ({ page, context }) => {
  await open(page);
  const second = await context.newPage();
  await second.goto('./');
  await expect(second.getByRole('heading', { name: /open in another tab/ })).toBeVisible({
    timeout: 30_000,
  });
  await second.getByRole('button', { name: 'Use it here' }).click();
  await expect(second.getByRole('switch', { name: 'Internet' })).toBeVisible({ timeout: 30_000 });
  await expect(page.getByRole('heading', { name: /open in another tab/ })).toBeVisible();
});

test('it works after the browser translates the page', async ({ page }) => {
  await open(page);
  // Chrome replaces every text with its own elements.
  const translate = () =>
    page.evaluate(() => {
      const walker = document.createTreeWalker(
        document.getElementById('app'),
        NodeFilter.SHOW_TEXT,
      );
      const texts = [];
      while (walker.nextNode())
        if (
          walker.currentNode.data.trim() &&
          !walker.currentNode.parentElement.closest('[translate=no]')
        )
          texts.push(walker.currentNode);
      for (const text of texts) {
        const font = document.createElement('font');
        font.textContent = text.data;
        text.replaceWith(font);
      }
    });
  await translate();
  await charge(page, '900');
  await expectPaid(page, '9.00');
  await translate();
  await page.getByRole('switch', { name: 'Internet' }).click();
  await expect(page.getByText('Unplugged', { exact: true })).toBeVisible();
  await page.getByRole('link', { name: /History/ }).click();
  await translate();
  await page.getByRole('button', { name: 'Returned', exact: true }).click();
  await page.getByRole('link', { name: 'Close the day' }).click();
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Count the cash. It knows.');
});

for (const screen of ['charge', 'history', 'close']) {
  test(`${screen} fits, reads well and has no accessibility faults`, async ({ page }, info) => {
    await page.emulateMedia({ reducedMotion: 'reduce' });
    await open(page, `./#${screen}`);
    const { violations } = await new AxeBuilder({ page }).analyze();
    expect(
      violations.map(({ id, nodes }) => `${id}: ${nodes.map(({ target }) => target)}`),
    ).toEqual([]);
    expect(
      await page.evaluate(() => document.documentElement.scrollWidth - innerWidth),
    ).toBeLessThanOrEqual(0);
    await page.screenshot({
      path: `test-results/look/${screen}-${info.project.name}.png`,
      fullPage: true,
    });
  });
}
