import { expect, test, type APIRequestContext, type Browser, type Page } from '@playwright/test';
import {
  ADMIN,
  csrfHeaders,
  firstProductId,
  isLocal,
  loginViaHttp,
  setFakeProvider,
  setStock,
  waitForFreshRateLimitWindow,
} from './support/bff';
import { CUSTOMER, loginInBrowser } from './support/ui';

// NFR-TST-02, phase 6.1: the main path through the browser - basket, checkout,
// the saga moving the status by itself, the admin completing or the customer
// cancelling. Every saga branch is covered faster by saga.spec.ts over HTTP;
// this spec proves the pages do it. Setup goes through the admin UI too
// (stock column, Dev tools), so those pages are exercised as well.

const STOCK = 100;
// Kafka, outbox relays and the payment step: seconds normally, more after
// pods restart (consumers wait for topic metadata, PR-0093).
const SAGA_TIMEOUT = 60_000;

let api: APIRequestContext;
let productId: string;
let productName: string;

test.describe.configure({ mode: 'serial' });

test.beforeAll(async ({ playwright, baseURL }) => {
  test.setTimeout(60_000);
  if (!isLocal(baseURL)) {
    throw new Error(
      `ui-order.spec.ts changes shared state; refusing to run against ${baseURL} (set E2E_ALLOW_REMOTE=1 to override).`,
    );
  }

  await waitForFreshRateLimitWindow();
  api = await playwright.request.newContext({ baseURL });
  await loginViaHttp(api, ADMIN);
  const fakeProvider = await api.get('/api/v1/fake-provider');
  test.skip(
    fakeProvider.status() === 404,
    'The fake provider switch is off in this environment (FR-PAY-01).',
  );
  productId = await firstProductId(api);
  productName = (
    (await (await api.get(`/api/v1/products/${productId}`)).json()) as {
      name: string;
    }
  ).name;
});

// Each test is two browser logins, several page loads and two polling pages
// - about a full budget on its own - so each starts on a fresh window.
test.beforeEach(async () => {
  await waitForFreshRateLimitWindow();
});

test.afterAll(async () => {
  if (!api) return;
  // Leave the stack as other specs (and people) expect it, even after a failure.
  try {
    if (productId) {
      const csrf = await csrfHeaders(api);
      await setFakeProvider(api, csrf, 'Succeed');
      await setStock(api, csrf, productId, STOCK);
    }
  } finally {
    await api.dispose();
  }
});

test('customer orders through the UI, the saga pays it, the admin completes it (FR-WEB-01/04)', async ({
  browser,
}) => {
  test.setTimeout(180_000);
  const admin = await adminPage(browser);
  await prepareStand(admin, 'Succeed');

  const customer = await customerPage(browser);
  const orderId = await placeOrderViaUi(customer);
  await expect(customer.getByTestId('order-status')).toHaveText('Paid', {
    timeout: SAGA_TIMEOUT,
  });
  await customer.close();

  await admin.goto('/');
  await admin.getByRole('link', { name: 'All orders' }).click();
  // the click must hit the filtered list, not the unfiltered one still shown
  const filtered = admin.waitForResponse(
    (r) => r.url().includes('/api/v1/orders?') && r.url().includes('status=Paid') && r.ok(),
  );
  await admin.getByLabel('Status').selectOption('Paid');
  await filtered;
  await admin.getByRole('link', { name: `Order ${orderId.slice(0, 8)}` }).click();
  await expect(admin.getByTestId('saga-state')).toHaveText('Paid', { timeout: SAGA_TIMEOUT });
  await expect(admin.getByRole('region', { name: 'Payment' })).toContainText('Succeeded');
  await expect(admin.getByRole('region', { name: 'Reservation' })).toContainText('Reserved');

  await admin.getByRole('button', { name: 'Complete order' }).click();

  await expect(admin.getByTestId('order-status')).toHaveText('Completed');
  // the order answers at once; the saga row follows through the page's polling
  await expect(admin.getByTestId('saga-state')).toHaveText('Completed', {
    timeout: SAGA_TIMEOUT,
  });
  await expect(admin.getByRole('button', { name: 'Cancel order' })).toHaveCount(0);
  await admin.close();
});

test('customer cancels after payment: refunded and released, seen on the admin page (FR-ORD-06, FR-PAY-02)', async ({
  browser,
}) => {
  test.setTimeout(180_000);
  const admin = await adminPage(browser);
  await prepareStand(admin, 'Succeed');

  const customer = await customerPage(browser);
  const orderId = await placeOrderViaUi(customer);
  await expect(customer.getByTestId('order-status')).toHaveText('Paid', {
    timeout: SAGA_TIMEOUT,
  });
  await customer.getByRole('button', { name: 'Cancel order' }).click();
  await expect(customer.getByTestId('order-status')).toHaveText('Cancelled (CustomerRequest)');
  await customer.close();

  // The admin page follows the compensation by itself until it is final.
  await admin.goto(`/admin/orders/${orderId}`);
  await expect(admin.getByTestId('saga-state')).toHaveText('Compensated', {
    timeout: SAGA_TIMEOUT,
  });
  await expect(admin.getByRole('region', { name: 'Payment' })).toContainText('Refunded');
  await expect(admin.getByRole('region', { name: 'Reservation' })).toContainText('Released');
  await admin.close();
});

async function adminPage(browser: Browser): Promise<Page> {
  const page = await (await browser.newContext()).newPage();
  await loginInBrowser(page, ADMIN);
  return page;
}

async function customerPage(browser: Browser): Promise<Page> {
  const context = await browser.newContext();
  // Baskets persist across runs: start this one empty. The context's request
  // shares its cookies, so the HTTP login also signs the page in.
  const request = context.request;
  await loginViaHttp(request, CUSTOMER);
  const cleared = await request.delete('/api/v1/basket', { headers: await csrfHeaders(request) });
  expect([200, 204, 404]).toContain(cleared.status());
  const page = await context.newPage();
  await page.goto('/');
  await page.getByRole('link', { name: 'Log out' }).waitFor();
  return page;
}

// Through the admin pages from step 6: stock on the products list, the fake
// provider mode on Dev tools.
async function prepareStand(admin: Page, mode: 'Succeed') {
  await admin.goto('/admin/products');
  // Usually already 100 and Succeed after the last run - so each write is
  // proven by its own response, not by text that may have been there before.
  const stockWritten = admin.waitForResponse(
    (r) => r.url().endsWith(`/api/v1/stock/${productId}`) && r.request().method() === 'PUT',
  );
  await admin.getByLabel(`New stock for ${productName}`, { exact: true }).fill(String(STOCK));
  await admin.getByRole('button', { name: `Set stock for ${productName}`, exact: true }).click();
  expect((await stockWritten).status()).toBe(200);
  await expect(admin.getByText(`${STOCK} available`).first()).toBeVisible();

  await admin.getByRole('link', { name: 'Dev tools' }).click();
  await admin.getByRole('radio', { name: mode, exact: true }).check();
  const modeWritten = admin.waitForResponse(
    (r) => r.url().endsWith('/api/v1/fake-provider') && r.request().method() === 'PUT',
  );
  await admin.getByRole('button', { name: 'Save' }).click();
  expect((await modeWritten).status()).toBe(200);
  await expect(admin.getByText(`In effect: ${mode}`)).toBeVisible();
}

async function placeOrderViaUi(customer: Page): Promise<string> {
  await customer.goto(`/products/${productId}`);
  await customer.getByRole('button', { name: 'Add to basket' }).click();
  await expect(customer.getByRole('link', { name: 'Basket (1)' })).toBeVisible();

  await customer.getByRole('link', { name: 'Basket (1)' }).click();
  await customer.getByRole('button', { name: 'Place order' }).click();
  await customer.waitForURL(/\/orders\/[0-9a-f-]{36}$/);
  return customer.url().split('/').pop()!;
}
