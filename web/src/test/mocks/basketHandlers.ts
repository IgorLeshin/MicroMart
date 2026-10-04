import { http, HttpResponse } from 'msw';
import type { components } from '../../shared/api/basket';
import { productFixtures } from './handlers';

type Basket = components['schemas']['Basket'];
type BasketItem = components['schemas']['BasketItem'];
type AddBasketItemInput = components['schemas']['AddBasketItemInput'];
type SetBasketItemQuantityInput = components['schemas']['SetBasketItemQuantityInput'];

interface StoredLine {
  productId: string;
  quantity: number;
}

// In-memory stand-in for Basket + its live Catalog lookup: the store keeps
// only productId/quantity (as Basket does), and every response enriches
// them from productFixtures plus the per-test overrides below.
let lines: readonly StoredLine[] = [];
let priceOverrides: ReadonlyMap<string, string> = new Map();
let unavailable: ReadonlySet<string> = new Set();

export function resetBasket(initial: readonly StoredLine[] = []): void {
  lines = initial;
  priceOverrides = new Map();
  unavailable = new Set();
}

export function setCatalogPrice(productId: string, amount: string): void {
  priceOverrides = new Map([...priceOverrides, [productId, amount]]);
}

export function makeUnavailable(productId: string): void {
  unavailable = new Set([...unavailable, productId]);
}

function enrich(line: StoredLine): BasketItem {
  const product = productFixtures.find((p) => p.id === line.productId);
  if (!product || unavailable.has(line.productId)) {
    return { ...line, productName: product?.name, isAvailable: false };
  }
  const amount = priceOverrides.get(line.productId) ?? product.price.amount;
  return {
    ...line,
    productName: product.name,
    unitPrice: { amount, currency: product.price.currency },
    isAvailable: true,
  };
}

export function currentBasket(): Basket {
  return {
    id: 'basket-1',
    userId: 'user-1',
    items: lines.map(enrich),
    updatedAt: '2026-10-04T12:00:00Z',
  };
}

const notInBasket = () =>
  HttpResponse.json(
    {
      type: 'about:blank',
      title: 'Not Found',
      status: 404,
      code: 'basket.item.not_found',
      traceId: 'test-trace-id',
    },
    { status: 404 },
  );

export const basketHandlers = [
  http.get('*/api/v1/basket', () => HttpResponse.json(currentBasket())),

  http.delete('*/api/v1/basket', () => {
    lines = [];
    return new HttpResponse(null, { status: 204 });
  }),

  http.post('*/api/v1/basket/items', async ({ request }) => {
    const body = (await request.json()) as AddBasketItemInput;
    const existing = lines.find((l) => l.productId === body.productId);
    lines = existing
      ? lines.map((l) =>
          l.productId === body.productId ? { ...l, quantity: l.quantity + body.quantity } : l,
        )
      : [...lines, { productId: body.productId, quantity: body.quantity }];
    return HttpResponse.json(currentBasket());
  }),

  http.put('*/api/v1/basket/items/:productId', async ({ params, request }) => {
    if (!lines.some((l) => l.productId === params.productId)) return notInBasket();
    const body = (await request.json()) as SetBasketItemQuantityInput;
    lines = lines.map((l) =>
      l.productId === params.productId ? { ...l, quantity: body.quantity } : l,
    );
    return HttpResponse.json(currentBasket());
  }),

  http.delete('*/api/v1/basket/items/:productId', ({ params }) => {
    if (!lines.some((l) => l.productId === params.productId)) return notInBasket();
    lines = lines.filter((l) => l.productId !== params.productId);
    return HttpResponse.json(currentBasket());
  }),
];
