import { randomUUID } from 'node:crypto';
import { expect, test, type APIRequestContext } from '@playwright/test';
import { waitForFreshRateLimitWindow } from './support/bff';

// Demo user from deploy/compose/keycloak/micromart-realm.json (dev-only
// credentials, never used outside this local Compose stack).
const ADMIN = { username: 'admin1', password: 'admin1-dev-only' };

// No SPA checkout UI exists yet (FR-WEB-01's cart/checkout page is a later
// phase) - same reasoning as basket.spec.ts: drive the Gateway-BFF OIDC flow
// over raw HTTP instead of a browser page.
async function loginViaHttp(
  request: APIRequestContext,
  user: { username: string; password: string },
) {
  const loginPage = await request.get('/bff/login');
  const html = await loginPage.text();

  const formTag = html.match(/<form[^>]*id="kc-form-login"[^>]*>/);
  if (!formTag) {
    throw new Error('Keycloak login form not found - got:\n' + html.slice(0, 500));
  }
  const action = formTag[0].match(/action="([^"]+)"/)?.[1]?.replace(/&amp;/g, '&');
  if (!action) {
    throw new Error('Keycloak login form has no action attribute');
  }

  const result = await request.post(action, {
    form: { username: user.username, password: user.password },
  });
  if (!result.ok()) {
    throw new Error(`Keycloak login submit failed: ${result.status()} ${await result.text()}`);
  }

  const authState = await request.get('/bff/user');
  const { isAuthenticated, username } = (await authState.json()) as {
    isAuthenticated: boolean;
    username: string | null;
  };
  if (!isAuthenticated || username !== user.username) {
    throw new Error(
      `Login did not take effect for ${user.username} (got: ${username ?? 'anonymous'})`,
    );
  }
}

async function csrfHeaders(request: APIRequestContext): Promise<Record<string, string>> {
  const response = await request.get('/bff/csrf');
  const { token } = (await response.json()) as { token: string };
  return { 'X-CSRF-TOKEN': token };
}

// Baskets persist across runs (see basket.spec.ts) - reset the one item
// under test first instead of assuming a pristine starting quantity.
async function resetBasketItem(
  request: APIRequestContext,
  productId: string,
  csrf: Record<string, string>,
) {
  const response = await request.delete(`/api/v1/basket/items/${productId}`, { headers: csrf });
  if (!response.ok() && response.status() !== 404) {
    throw new Error(`Failed to reset basket item: ${response.status()} ${await response.text()}`);
  }
}

// Absolute set (inventory.openapi.yaml: PUT is upsert-to-absolute, not
// relative) - this is what makes the decrement assertions below independent
// of whatever a previous run of this same test already decremented.
async function setStock(
  request: APIRequestContext,
  productId: string,
  quantity: number,
  csrf: Record<string, string>,
) {
  const response = await request.put(`/api/v1/stock/${productId}`, {
    headers: csrf,
    data: { quantity },
  });
  if (!response.ok()) {
    throw new Error(`Failed to set stock: ${response.status()} ${await response.text()}`);
  }
  return response.json() as Promise<{ quantity: number }>;
}

async function getStock(request: APIRequestContext, productId: string) {
  const response = await request.get(`/api/v1/stock/${productId}`);
  if (!response.ok()) {
    throw new Error(`Failed to get stock: ${response.status()} ${await response.text()}`);
  }
  return response.json() as Promise<{ quantity: number; updatedAt: string }>;
}

// The `order.created` consumer runs asynchronously off Kafka (NFR-ARC-03/04)
// - there is no synchronous signal that Inventory has caught up, so polling
// is the only correct way to observe the decrement from outside the stack.
// Each poll is itself a request against Gateway's rate limiter that the rest
// of this suite is already close to exhausting (see the comment on the test
// below) - a long wait before the first check (local processing is normally
// well under this) plus a small, capped number of follow-up attempts keeps
// this bounded to a handful of requests instead of dozens of tight retries.
async function waitForStockQuantity(
  request: APIRequestContext,
  productId: string,
  expectedQuantity: number,
  maxAttempts = 4,
) {
  let last: { quantity: number; updatedAt: string } | undefined;
  for (let attempt = 0; attempt < maxAttempts; attempt++) {
    await new Promise((resolve) => setTimeout(resolve, 2500));
    last = await getStock(request, productId);
    if (last.quantity === expectedQuantity) {
      return last;
    }
  }
  throw new Error(
    `Stock for ${productId} never reached ${expectedQuantity}, last seen: ${JSON.stringify(last)}`,
  );
}

// One test, one login, one checkout: two earlier, more "properly separated"
// versions of this (first two tests each logging in fresh, then one test
// with a separate admin + customer context) both pushed the whole suite's
// request count for this one fast (~10s) run over Gateway's rate limiter
// (NFR-SEC-03, 100 req/10s/IP, see playwright.config.ts's comment on it) -
// caught live as a real 429 on the full suite, passing only in isolation.
// admin1 works as the sole identity here the same way basket.spec.ts's
// isolation test uses it as "just a second customer" - Order/Basket
// authorize any authenticated caller by `sub`, not by role, so the one
// admin1 login covers both the customer-side checkout and the admin-only
// stock endpoints, at half the login cost of a separate customer identity.
test('checking out creates an order from the basket, clears it, appears in history, decrements inventory, and is idempotent on retry (FR-ORD-01/03/04, FR-BSK-04, FR-INV-04, NFR-ARC-04)', async ({
  request,
}) => {
  // Gateway's rate limiter is a *fixed* window (NFR-SEC-03,
  // GatewayRateLimits.cs) anchored to this suite's first request, not to the
  // wall clock - the other four spec files finish in a few seconds and this
  // test's own login-plus-checkout-plus-poll count is enough on its own to
  // land inside the same 100-permit window and get 429'd (caught live, see
  // the earlier version's comments on waitForStockQuantity/this test - both
  // reducing the request count and shrinking the poll still weren't enough).
  // Waiting a full window out first guarantees a fresh budget rather than
  // fighting the exact remaining count of an already part-spent window.
  await waitForFreshRateLimitWindow();

  await loginViaHttp(request, ADMIN);
  const csrf = await csrfHeaders(request);

  const productsResponse = await request.get('/api/v1/products?page=1&pageSize=1');
  const products = await productsResponse.json();
  const productId = products.items[0].id as string;

  await setStock(request, productId, 100, csrf);
  await resetBasketItem(request, productId, csrf);
  const addResponse = await request.post('/api/v1/basket/items', {
    headers: csrf,
    data: { productId, quantity: 3 },
  });
  expect(addResponse.ok(), await addResponse.text()).toBeTruthy();

  const idempotencyKey = randomUUID();
  const createResponse = await request.post('/api/v1/orders', {
    headers: { ...csrf, 'Idempotency-Key': idempotencyKey },
  });
  expect(createResponse.status(), await createResponse.text()).toBe(201);
  const order = await createResponse.json();
  expect(order.status).toBe('Created');
  expect(order.items.some((item: { productId: string }) => item.productId === productId)).toBe(
    true,
  );

  // FR-BSK-04: a successful checkout clears the basket it was placed from.
  const basketResponse = await request.get('/api/v1/basket');
  const basket = await basketResponse.json();
  expect(basket.items.some((item: { productId: string }) => item.productId === productId)).toBe(
    false,
  );

  const getOrderResponse = await request.get(`/api/v1/orders/${order.id}`);
  expect(getOrderResponse.ok(), await getOrderResponse.text()).toBeTruthy();
  expect((await getOrderResponse.json()).id).toBe(order.id);

  const listResponse = await request.get('/api/v1/orders?page=1&pageSize=5');
  const list = await listResponse.json();
  expect(list.items.some((item: { id: string }) => item.id === order.id)).toBe(true);

  await waitForStockQuantity(request, productId, 97);

  // FR-ORD-04: replaying the same Idempotency-Key returns the same order
  // instead of placing a second one.
  const retryResponse = await request.post('/api/v1/orders', {
    headers: { ...csrf, 'Idempotency-Key': idempotencyKey },
  });
  expect(retryResponse.status(), await retryResponse.text()).toBe(201);
  const retryOrder = await retryResponse.json();
  expect(retryOrder.id).toBe(order.id);

  // NFR-ARC-04: no second `order.created` was published for the retry, so
  // stock must stay at 97 - give the (correctly) idle consumer a moment it
  // would need if it wrongly reprocessed, then assert it hasn't moved.
  await new Promise((resolve) => setTimeout(resolve, 3000));
  const stockAfterRetry = await getStock(request, productId);
  expect(stockAfterRetry.quantity).toBe(97);
});
