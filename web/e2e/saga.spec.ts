import { expect, test, type APIRequestContext } from '@playwright/test';
import {
  ADMIN,
  csrfHeaders,
  firstProductId,
  getOptional,
  getOrder,
  getStock,
  loginViaHttp,
  placeOrder,
  setFakeProvider,
  setStock,
  waitFor,
  type Order,
} from './support/bff';

// Phase 6 exit criteria (docs/07-order-saga.md "Сценарии и итоговое
// состояние"): every scenario ends in a consistent state - order status,
// reservation and payment agree. Driven against one running stack by
// switching Payment's fake provider at runtime (FR-PAY-01; the switch exists
// only in compose and overlays/local).
//
// Not here: the saga deadline (FR-ORD-07) - 5 minutes is too long for this
// suite; it is covered by Order's integration tests and was checked live in
// PR-0082/PR-0083.
//
// Serial with one login: the fake provider is process-wide state, and every
// extra login costs Gateway rate-limit budget (see checkout.spec.ts).

type Payment = {
  status: string;
  failureReason: string | null;
  amount: { amount: string; currency: string };
};
type Reservation = { status: string };

let api: APIRequestContext;
let csrf: Record<string, string>;
let productId: string;

const STOCK = 100;

function orderReaches(orderId: string, status: string, timeoutMs?: number) {
  return waitFor(
    () => getOrder(api, orderId),
    (o) => o.status === status,
    `order ${orderId} ${status}`,
    timeoutMs,
  );
}

function paymentOf(orderId: string) {
  return getOptional<Payment>(api, `/api/v1/payments/${orderId}`);
}

function reservationOf(orderId: string) {
  return getOptional<Reservation>(api, `/api/v1/reservations/${orderId}`);
}

// The orchestrator's own view (ADR-0022, admin only): where the saga stands
// and whether every compensation was confirmed - one request instead of
// asking each participant.
type Saga = { state: string; releasePending: boolean; refundPending: boolean };

function sagaReaches(orderId: string, state: string) {
  return waitFor(
    () => getOptional<Saga>(api, `/api/v1/orders/${orderId}/saga`),
    (s) => s?.state === state,
    `saga ${orderId} ${state}`,
  );
}

// release-reservation and refund-payment go to different participants -
// one finishing says nothing about the other, so each is awaited on its own.
async function releasedWithStockBack(orderId: string, quantity: number) {
  await waitFor(
    () => reservationOf(orderId),
    (r) => r?.status === 'Released',
    'reservation Released',
  );
  await waitFor(
    () => getStock(api, productId),
    (q) => q === quantity,
    `stock back to ${quantity}`,
  );
}

// This spec rewrites stock and switches the fake provider for every user of
// the stack it points at (security review, step 7): local stacks only.
function isLocal(baseURL: string | undefined) {
  const host = baseURL ? new URL(baseURL).hostname : '';
  return (
    host === 'localhost' ||
    host === '127.0.0.1' ||
    host.endsWith('.local') ||
    process.env.E2E_ALLOW_REMOTE === '1'
  );
}

async function freshOrder(quantity: number): Promise<Order> {
  await setStock(api, csrf, productId, STOCK);
  return placeOrder(api, csrf, productId, quantity);
}

test.describe.configure({ mode: 'serial' });

test.beforeAll(async ({ playwright, baseURL }) => {
  test.setTimeout(60_000);
  if (!isLocal(baseURL)) {
    throw new Error(
      `saga.spec.ts changes shared state; refusing to run against ${baseURL} (set E2E_ALLOW_REMOTE=1 to override).`,
    );
  }

  // A fresh rate-limit window (fixed window, see checkout.spec.ts).
  await new Promise((resolve) => setTimeout(resolve, 11_000));
  api = await playwright.request.newContext({ baseURL });
  await loginViaHttp(api, ADMIN);
  csrf = await csrfHeaders(api);
  const fakeProvider = await api.get('/api/v1/fake-provider');
  test.skip(
    fakeProvider.status() === 404,
    'The fake provider switch is off in this environment (FR-PAY-01).',
  );
  productId = await firstProductId(api);
});

test.afterAll(async () => {
  if (!api) {
    return;
  }

  // Leave the stack as other specs (and people) expect it, even after a
  // failure midway - a leftover Decline/Timeout or stock of 2 would break
  // everything that runs next.
  try {
    if (productId) {
      await setFakeProvider(api, csrf, 'Succeed');
      await setStock(api, csrf, productId, STOCK);
    }
  } finally {
    await api.dispose();
  }
});

test('success: reserved, charged, Paid; admin completes it; a completed order cannot be cancelled (FR-ORD-02/05/06, FR-PAY-01)', async () => {
  await setFakeProvider(api, csrf, 'Succeed');
  const order = await freshOrder(3);

  await orderReaches(order.id, 'Paid');
  const payment = await paymentOf(order.id);
  expect(payment?.status).toBe('Succeeded');
  expect(payment?.amount).toEqual(order.totalAmount);
  expect((await reservationOf(order.id))?.status).toBe('Reserved');
  expect(await getStock(api, productId)).toBe(STOCK - 3);
  await sagaReaches(order.id, 'Paid');

  const completed = await api.post(`/api/v1/orders/${order.id}/complete`, { headers: csrf });
  expect(completed.status(), await completed.text()).toBe(200);
  expect(((await completed.json()) as Order).status).toBe('Completed');
  await sagaReaches(order.id, 'Completed');
  const cancel = await api.post(`/api/v1/orders/${order.id}/cancel`, { headers: csrf });
  expect(cancel.status()).toBe(409);
});

test('customer cancels after payment: refunded, reservation released, stock back (FR-ORD-06, FR-PAY-02)', async () => {
  await setFakeProvider(api, csrf, 'Succeed');
  const order = await freshOrder(2);
  await orderReaches(order.id, 'Paid');

  const cancel = await api.post(`/api/v1/orders/${order.id}/cancel`, { headers: csrf });
  expect(cancel.status(), await cancel.text()).toBe(200);
  expect(((await cancel.json()) as Order).cancellationReason).toBe('CustomerRequest');

  await waitFor(
    () => paymentOf(order.id),
    (p) => p?.status === 'Refunded',
    'payment Refunded',
  );
  await releasedWithStockBack(order.id, STOCK);
  // Both compensations confirmed back to the orchestrator.
  await sagaReaches(order.id, 'Compensated');
});

test('payment declined: Cancelled (PaymentFailed), reservation released (FR-PAY-01, FR-INV-02)', async () => {
  await setFakeProvider(api, csrf, 'Decline');
  const order = await freshOrder(2);

  const cancelled = await orderReaches(order.id, 'Cancelled');
  expect(cancelled.cancellationReason).toBe('PaymentFailed');
  const payment = await paymentOf(order.id);
  expect(payment?.status).toBe('Failed');
  expect(payment?.failureReason).toBe('Declined');
  await releasedWithStockBack(order.id, STOCK);
  // Nothing was charged, so only the release was awaited.
  const saga = await sagaReaches(order.id, 'Compensated');
  expect(saga?.refundPending).toBe(false);
});

test('not enough stock: Cancelled (OutOfStock), nothing reserved, nothing charged (FR-INV-03)', async () => {
  await setFakeProvider(api, csrf, 'Succeed');
  await setStock(api, csrf, productId, 2);
  const order = await placeOrder(api, csrf, productId, 3);

  const cancelled = await orderReaches(order.id, 'Cancelled');
  expect(cancelled.cancellationReason).toBe('OutOfStock');
  expect(await reservationOf(order.id)).toBeNull();
  expect(await paymentOf(order.id)).toBeNull();
  expect(await getStock(api, productId)).toBe(2);
  await sagaReaches(order.id, 'Rejected');
});

// Every attempt hangs past Polly's 5 s timeout: 4 attempts + backoff take
// ~35 s before Payment gives up (docs/07 Payment).
test('payment provider times out: Cancelled (PaymentFailed), payment Failed (ProviderTimeout)', async () => {
  test.setTimeout(120_000);
  await setFakeProvider(api, csrf, 'Timeout');
  const order = await freshOrder(1);

  const cancelled = await orderReaches(order.id, 'Cancelled', 75_000);
  expect(cancelled.cancellationReason).toBe('PaymentFailed');
  const payment = await paymentOf(order.id);
  expect(payment?.status).toBe('Failed');
  expect(payment?.failureReason).toBe('ProviderTimeout');
  await releasedWithStockBack(order.id, STOCK);
  await sagaReaches(order.id, 'Compensated');
});
