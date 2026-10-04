import { http, HttpResponse } from 'msw';
import type { components as InventoryComponents } from '../../shared/api/inventory';
import type { components as PaymentComponents } from '../../shared/api/payment';

type Stock = InventoryComponents['schemas']['Stock'];
type FakeProviderSettings = PaymentComponents['schemas']['FakeProviderSettings'];

// In-memory stand-ins for the admin levers: Inventory stock (no implicit
// zero - an unset level is 404) and Payment's fake provider switch (404 when
// the environment does not allow it, as outside local overlays).
let stock: ReadonlyMap<string, number> = new Map();
let fakeProvider: FakeProviderSettings | null = { mode: 'Succeed', failureRate: 0.5 };
let stockWrites: readonly { productId: string; body: unknown }[] = [];
let stockListReads: readonly (readonly string[])[] = [];
let fakeProviderWrites: readonly unknown[] = [];
let fakeProviderGets = 0;

export function resetAdminTools(): void {
  stock = new Map();
  fakeProvider = { mode: 'Succeed', failureRate: 0.5 };
  stockWrites = [];
  stockListReads = [];
  fakeProviderWrites = [];
  fakeProviderGets = 0;
}

export function setStockLevel(productId: string, quantity: number): void {
  stock = new Map([...stock, [productId, quantity]]);
}

// Another admin, tab or a payment-api restart changed it behind the page.
export function setFakeProviderMode(mode: FakeProviderSettings['mode']): void {
  if (fakeProvider) fakeProvider = { ...fakeProvider, mode };
}

export function disableFakeProviderSwitch(): void {
  fakeProvider = null;
}

export function stockWriteLog(): readonly { productId: string; body: unknown }[] {
  return stockWrites;
}

// productId values of each listStock request, as sent.
export function stockListReadLog(): readonly (readonly string[])[] {
  return stockListReads;
}

export function fakeProviderReads(): number {
  return fakeProviderGets;
}

export function fakeProviderWriteLog(): readonly unknown[] {
  return fakeProviderWrites;
}

const MODES: readonly FakeProviderSettings['mode'][] = ['Succeed', 'Decline', 'Timeout', 'Random'];

const problem = (status: number, code: string, detail?: string) =>
  HttpResponse.json(
    { type: 'about:blank', title: 'Error', status, code, detail, traceId: 'test-trace-id' },
    { status },
  );

const toStock = (productId: string, quantity: number): Stock => ({
  productId,
  quantity,
  updatedAt: '2026-10-04T12:00:00Z',
});

export const adminToolHandlers = [
  // listStock only - no per-product GET handler, so a page that went back to
  // one read per row fails on the unhandled request.
  http.get('*/api/v1/stock', ({ request }) => {
    const ids = new URL(request.url).searchParams.getAll('productId');
    stockListReads = [...stockListReads, ids];
    // As Inventory counts them: 1..100 distinct ids, repeats count once.
    const distinct = new Set(ids);
    if (distinct.size === 0 || distinct.size > 100) {
      return problem(400, 'validation', 'productId: 1 to 100 distinct values.');
    }
    const items = [...distinct].flatMap((id) => {
      const quantity = stock.get(id);
      return quantity === undefined ? [] : [toStock(id, quantity)];
    });
    return HttpResponse.json({ items });
  }),

  http.put('*/api/v1/stock/:productId', async ({ params, request }) => {
    const productId = String(params.productId);
    const body = (await request.json()) as { quantity?: unknown };
    stockWrites = [...stockWrites, { productId, body }];
    const { quantity } = body;
    if (typeof quantity !== 'number' || !Number.isInteger(quantity) || quantity < 0) {
      return problem(400, 'validation', 'Quantity must be a whole number, 0 or more.');
    }
    setStockLevel(productId, quantity);
    return HttpResponse.json(toStock(productId, quantity));
  }),

  http.get('*/api/v1/fake-provider', () => {
    fakeProviderGets += 1;
    return fakeProvider ? HttpResponse.json(fakeProvider) : problem(404, 'not_found');
  }),

  http.put('*/api/v1/fake-provider', async ({ request }) => {
    if (!fakeProvider) return problem(404, 'not_found');
    const body = (await request.json()) as Partial<FakeProviderSettings>;
    fakeProviderWrites = [...fakeProviderWrites, body];
    // As Payment validates it: mode from the enum, failureRate in [0, 1]
    // (default 0.5 when omitted).
    const failureRate = body.failureRate ?? 0.5;
    if (!body.mode || !MODES.includes(body.mode)) {
      return problem(400, 'validation', 'Unknown mode.');
    }
    if (typeof failureRate !== 'number' || failureRate < 0 || failureRate > 1) {
      return problem(400, 'validation', 'failureRate must be between 0 and 1.');
    }
    fakeProvider = { mode: body.mode, failureRate };
    return HttpResponse.json(fakeProvider);
  }),
];
