import { expect, test, type APIRequestContext } from '@playwright/test';

// Demo users from deploy/compose/keycloak/micromart-realm.json (dev-only
// credentials, never used outside this local Compose stack). admin1 is used
// in the isolation test purely as a second, distinct account - Basket.Api
// authorizes any authenticated caller by their token's `sub`, not by role
// (basket.openapi.yaml), so its admin role is irrelevant here.
const CUSTOMER1 = { username: 'customer1', password: 'customer1-dev-only' };
const CUSTOMER2 = { username: 'admin1', password: 'admin1-dev-only' };

// No SPA basket UI exists yet (FR-WEB-01's cart page lands with checkout in
// phase 3) - this drives the same Gateway-BFF OIDC flow as auth.spec.ts's
// browser-based `login`, but over raw HTTP via Playwright's `request`
// fixture instead of a browser page. The Gateway (not the browser) is the
// actual OIDC client and does the Authorization Code + PKCE work server-
// side; walking through it by hand only means acting like a human on
// Keycloak's own login form - submit its action URL - since
// APIRequestContext already follows redirects and keeps cookies across
// origins (localhost:3000 -> localhost:8081 -> localhost:3000) on its own.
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

  // Wrong/rotated credentials make Keycloak re-render its own login page
  // with a 200 (not a redirect, not a non-2xx status) - `result.ok()` alone
  // wouldn't catch that. Checking the session actually landed authenticated
  // turns a silent no-op into a failure right where the real cause is,
  // instead of a confusing 401 several requests later in the test body.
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

// Baskets are durably persisted (FR-BSK-02, not ephemeral) - this dev
// Compose stack's Postgres volume carries state across runs and across
// manual live-verification sessions (PR-0028/0029 already added items to
// customer1's basket by hand). addBasketItem also merges into any existing
// quantity rather than setting it (basket.openapi.yaml), so a test that
// assumed a pristine starting quantity would be flaky against real,
// persistent state - this resets the one item under test first instead of
// assuming what's already there.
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

test('a customer can add, update the quantity of, and remove a basket item', async ({
  request,
}) => {
  await loginViaHttp(request, CUSTOMER1);

  const productsResponse = await request.get('/api/v1/products?page=1&pageSize=1');
  const products = await productsResponse.json();
  const productId = products.items[0].id as string;
  const csrf = await csrfHeaders(request);
  await resetBasketItem(request, productId, csrf);

  const addResponse = await request.post('/api/v1/basket/items', {
    headers: csrf,
    data: { productId, quantity: 2 },
  });
  expect(addResponse.ok(), await addResponse.text()).toBeTruthy();
  let basket = await addResponse.json();
  expect(
    basket.items.find((item: { productId: string }) => item.productId === productId)?.quantity,
  ).toBe(2);

  const updateResponse = await request.put(`/api/v1/basket/items/${productId}`, {
    headers: csrf,
    data: { quantity: 5 },
  });
  expect(updateResponse.ok(), await updateResponse.text()).toBeTruthy();
  basket = await updateResponse.json();
  expect(
    basket.items.find((item: { productId: string }) => item.productId === productId)?.quantity,
  ).toBe(5);

  const removeResponse = await request.delete(`/api/v1/basket/items/${productId}`, {
    headers: csrf,
  });
  expect(removeResponse.ok(), await removeResponse.text()).toBeTruthy();
  basket = await removeResponse.json();
  expect(
    basket.items.find((item: { productId: string }) => item.productId === productId),
  ).toBeUndefined();
});

test("a customer cannot read another customer's basket (phase 2 exit criterion)", async ({
  playwright,
  baseURL,
}) => {
  const context1 = await playwright.request.newContext({ baseURL });
  const context2 = await playwright.request.newContext({ baseURL });

  try {
    await loginViaHttp(context1, CUSTOMER1);
    await loginViaHttp(context2, CUSTOMER2);

    const productsResponse = await context1.get('/api/v1/products?page=1&pageSize=1');
    const products = await productsResponse.json();
    const productId = products.items[0].id as string;

    const csrf1 = await csrfHeaders(context1);
    const csrf2 = await csrfHeaders(context2);
    // Symmetric reset: the same persisted-state flake class that hit
    // customer1's basket in the test above (see resetBasketItem's comment)
    // applies just as much to whichever account plays "the other customer"
    // here - without this, an unrelated leftover item in admin1's basket
    // would fail this assertion for the wrong reason (stale data, not a
    // real isolation bug).
    await resetBasketItem(context1, productId, csrf1);
    await resetBasketItem(context2, productId, csrf2);

    const addResponse = await context1.post('/api/v1/basket/items', {
      headers: csrf1,
      data: { productId, quantity: 1 },
    });
    expect(addResponse.ok(), await addResponse.text()).toBeTruthy();
    const basket1 = await addResponse.json();

    const basket2Response = await context2.get('/api/v1/basket');
    expect(basket2Response.ok(), await basket2Response.text()).toBeTruthy();
    const basket2 = await basket2Response.json();

    // Structural isolation (basket.openapi.yaml: there is no basket-by-id
    // endpoint at all, only "my basket") - this asserts the two callers
    // land on genuinely different baskets, not just that a filter hid rows.
    expect(basket2.id).not.toBe(basket1.id);
    expect(basket2.userId).not.toBe(basket1.userId);
    expect(basket2.items.some((item: { productId: string }) => item.productId === productId)).toBe(
      false,
    );
  } finally {
    await context1.dispose();
    await context2.dispose();
  }
});
