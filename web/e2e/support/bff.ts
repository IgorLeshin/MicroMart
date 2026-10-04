import { randomUUID } from 'node:crypto';
import type { APIRequestContext, APIResponse } from '@playwright/test';

// Gateway-BFF helpers over raw HTTP (no SPA checkout/admin pages for these
// flows yet - same approach as checkout.spec.ts/basket.spec.ts, which keep
// their own older copies of the first helpers).

export type User = { username: string; password: string };

// Demo user from deploy/compose/keycloak/micromart-realm.json (dev-only
// credentials, never used outside the local stacks). Order/Basket authorize
// by `sub`, so admin1 is both the customer and the admin here.
export const ADMIN: User = { username: 'admin1', password: 'admin1-dev-only' };

export async function loginViaHttp(request: APIRequestContext, user: User) {
  const html = await (await request.get('/bff/login')).text();
  const formTag = html.match(/<form[^>]*id="kc-form-login"[^>]*>/);
  const action = formTag?.[0].match(/action="([^"]+)"/)?.[1]?.replace(/&amp;/g, '&');
  if (!action) {
    throw new Error('Keycloak login form not found - got:\n' + html.slice(0, 500));
  }

  const result = await request.post(action, {
    form: { username: user.username, password: user.password },
  });
  if (!result.ok()) {
    throw new Error(`Keycloak login submit failed: ${result.status()} ${await result.text()}`);
  }

  const state = (await (await request.get('/bff/user')).json()) as {
    isAuthenticated: boolean;
    username: string | null;
  };
  if (!state.isAuthenticated || state.username !== user.username) {
    throw new Error(
      `Login did not take effect for ${user.username} (got: ${state.username ?? 'anonymous'})`,
    );
  }
}

export async function csrfHeaders(request: APIRequestContext): Promise<Record<string, string>> {
  const { token } = (await (await request.get('/bff/csrf')).json()) as { token: string };
  return { 'X-CSRF-TOKEN': token };
}

async function ok<T>(response: APIResponse, what: string): Promise<T> {
  if (!response.ok()) {
    throw new Error(`${what} failed: ${response.status()} ${await response.text()}`);
  }
  return (await response.json()) as T;
}

export async function firstProductId(request: APIRequestContext): Promise<string> {
  const products = await ok<{ items: { id: string }[] }>(
    await request.get('/api/v1/products?page=1&pageSize=1'),
    'List products',
  );
  return products.items[0].id;
}

// Absolute set (inventory.openapi.yaml PUT is upsert-to-absolute).
export async function setStock(
  request: APIRequestContext,
  csrf: Record<string, string>,
  productId: string,
  quantity: number,
) {
  await ok(
    await request.put(`/api/v1/stock/${productId}`, { headers: csrf, data: { quantity } }),
    'Set stock',
  );
}

export async function getStock(request: APIRequestContext, productId: string): Promise<number> {
  return (
    await ok<{ quantity: number }>(await request.get(`/api/v1/stock/${productId}`), 'Get stock')
  ).quantity;
}

export type Order = {
  id: string;
  status: string;
  cancellationReason: string | null;
  totalAmount: { amount: string; currency: string };
};

// Baskets persist across runs: reset the item first, then check out exactly
// `quantity` of it.
export async function placeOrder(
  request: APIRequestContext,
  csrf: Record<string, string>,
  productId: string,
  quantity: number,
): Promise<Order> {
  const reset = await request.delete(`/api/v1/basket/items/${productId}`, { headers: csrf });
  if (!reset.ok() && reset.status() !== 404) {
    throw new Error(`Reset basket item failed: ${reset.status()} ${await reset.text()}`);
  }
  await ok(
    await request.post('/api/v1/basket/items', { headers: csrf, data: { productId, quantity } }),
    'Add to basket',
  );
  const created = await request.post('/api/v1/orders', {
    headers: { ...csrf, 'Idempotency-Key': randomUUID() },
  });
  if (created.status() !== 201) {
    throw new Error(`Create order failed: ${created.status()} ${await created.text()}`);
  }
  return (await created.json()) as Order;
}

export async function getOrder(request: APIRequestContext, orderId: string): Promise<Order> {
  return ok<Order>(await request.get(`/api/v1/orders/${orderId}`), 'Get order');
}

// GET that may legitimately be 404 (no payment / no reservation).
export async function getOptional<T>(request: APIRequestContext, path: string): Promise<T | null> {
  const response = await request.get(path);
  if (response.status() === 404) {
    return null;
  }
  return ok<T>(response, `GET ${path}`);
}

export type FakeProviderMode = 'Succeed' | 'Decline' | 'Timeout' | 'Random';

export async function setFakeProvider(
  request: APIRequestContext,
  csrf: Record<string, string>,
  mode: FakeProviderMode,
) {
  await ok(
    await request.put('/api/v1/fake-provider', { headers: csrf, data: { mode } }),
    'Switch fake provider',
  );
}

// The saga runs asynchronously over Kafka: polling is the only way to see it
// from outside. First probe at once, then sparse polls (every 2.5 s) keep
// the suite inside Gateway's rate limit (NFR-SEC-03, 100 requests / 10 s per IP).
export async function waitFor<T>(
  probe: () => Promise<T>,
  done: (value: T) => boolean,
  what: string,
  timeoutMs = 20_000,
): Promise<T> {
  const deadline = Date.now() + timeoutMs;
  let last: T | undefined;
  for (;;) {
    last = await probe();
    if (done(last)) {
      return last;
    }
    if (Date.now() >= deadline) {
      break;
    }
    await new Promise((resolve) => setTimeout(resolve, 2500));
  }
  throw new Error(`${what} not reached within ${timeoutMs} ms, last seen: ${JSON.stringify(last)}`);
}

// The Gateway allows 100 requests per 10 s per IP in fixed windows
// (GatewayRateLimits, NFR-SEC-03), and with one worker every spec shares
// that IP. A spec that follows a dense one (several logins and full page
// loads within seconds - each load is 3-5 header requests) starts by waiting
// a whole window out: a fresh budget, not a guess at what is left of the
// current one. Sized for one real user, the limit is not raised for tests.
export async function waitForFreshRateLimitWindow(): Promise<void> {
  await new Promise((resolve) => setTimeout(resolve, 11_000));
}

// Specs that rewrite stock and switch the fake provider change it for every
// user of the stack they point at (security review, phase 6 step 7): local
// stacks only.
export function isLocal(baseURL: string | undefined) {
  const host = baseURL ? new URL(baseURL).hostname : '';
  return (
    host === 'localhost' ||
    host === '127.0.0.1' ||
    host.endsWith('.local') ||
    process.env.E2E_ALLOW_REMOTE === '1'
  );
}
