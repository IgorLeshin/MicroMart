import { http, HttpResponse } from 'msw';
import type { components } from '../../shared/api/order';
import { currentBasket, resetBasket } from './basketHandlers';

type Order = components['schemas']['Order'];
type OrderStatus = components['schemas']['OrderStatus'];
type CancellationReason = components['schemas']['CancellationReason'];

// In-memory stand-in for Order. The saga is not simulated: tests move an
// order along with setOrderStatus, the way Inventory/Payment replies would.
export const CUSTOMER_ID = 'aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa';
let orders: readonly Order[] = [];
let byIdempotencyKey: ReadonlyMap<string, string> = new Map();
let createKeys: readonly string[] = [];

export function resetOrders(initial: readonly Order[] = []): void {
  orders = initial;
  byIdempotencyKey = new Map();
  createKeys = [];
}

export function storedOrders(): readonly Order[] {
  return orders;
}

// Idempotency-Key of every POST /orders received, in order.
export function createOrderKeys(): readonly string[] {
  return createKeys;
}

export function setOrderStatus(
  id: string,
  status: OrderStatus,
  cancellationReason: CancellationReason | null = null,
): void {
  orders = orders.map((o) => (o.id === id ? { ...o, status, cancellationReason } : o));
}

export function makeOrder(overrides: Partial<Order> = {}): Order {
  return {
    id: crypto.randomUUID(),
    userId: CUSTOMER_ID,
    status: 'Created',
    cancellationReason: null,
    items: [
      {
        productId: '33333333-3333-3333-3333-333333333333',
        productName: 'Clean Code',
        quantity: 1,
        unitPrice: { amount: '29.90', currency: 'EUR' },
      },
    ],
    totalAmount: { amount: '29.90', currency: 'EUR' },
    createdAt: '2026-10-04T12:00:00Z',
    ...overrides,
  };
}

const problem = (status: number, code: string, detail: string) =>
  HttpResponse.json(
    { type: 'about:blank', title: 'Error', status, code, detail, traceId: 'test-trace-id' },
    { status },
  );

function placeOrder(): Order | null {
  const items = currentBasket().items;
  if (items.length === 0) return null;
  const cents = items.reduce(
    (sum, i) => sum + Math.round(Number(i.unitPrice?.amount ?? 0) * 100) * i.quantity,
    0,
  );
  return makeOrder({
    items: items.map((i) => ({
      productId: i.productId,
      productName: i.productName ?? '',
      quantity: i.quantity,
      unitPrice: i.unitPrice ?? { amount: '0.00', currency: 'EUR' },
    })),
    totalAmount: { amount: (cents / 100).toFixed(2), currency: 'EUR' },
    createdAt: new Date(Date.UTC(2026, 9, 4, 12, 0, orders.length)).toISOString(),
  });
}

export const orderHandlers = [
  http.post('*/api/v1/orders', ({ request }) => {
    const key = request.headers.get('Idempotency-Key');
    if (!key) return problem(400, 'validation', 'Idempotency-Key is required.');
    createKeys = [...createKeys, key];
    const replayed = byIdempotencyKey.get(key);
    if (replayed)
      return HttpResponse.json(
        orders.find((o) => o.id === replayed),
        { status: 201 },
      );

    const order = placeOrder();
    if (!order) {
      return problem(422, 'order.basket.empty', 'Cannot place an order from an empty basket.');
    }
    orders = [...orders, order];
    byIdempotencyKey = new Map([...byIdempotencyKey, [key, order.id]]);
    resetBasket();
    return HttpResponse.json(order, { status: 201 });
  }),

  http.get('*/api/v1/orders', ({ request }) => {
    const url = new URL(request.url);
    const page = Number(url.searchParams.get('page') ?? '1');
    const pageSize = Number(url.searchParams.get('pageSize') ?? '20');
    const status = url.searchParams.get('status');
    const matching = [...orders]
      .filter((o) => status === null || o.status === status)
      .sort((a, b) => b.createdAt.localeCompare(a.createdAt));
    const start = (page - 1) * pageSize;
    return HttpResponse.json({
      items: matching.slice(start, start + pageSize),
      page,
      pageSize,
      total: matching.length,
    });
  }),

  http.get('*/api/v1/orders/:id', ({ params }) => {
    const order = orders.find((o) => o.id === params.id);
    return order ? HttpResponse.json(order) : problem(404, 'order.not_found', 'Order not found.');
  }),

  http.post('*/api/v1/orders/:id/cancel', ({ params }) => {
    const order = orders.find((o) => o.id === params.id);
    if (!order) return problem(404, 'order.not_found', 'Order not found.');
    if (order.status === 'Completed') {
      return problem(409, 'order.status.invalid_transition', 'Order is Completed.');
    }
    if (order.status !== 'Cancelled') setOrderStatus(order.id, 'Cancelled', 'CustomerRequest');
    return HttpResponse.json(orders.find((o) => o.id === params.id));
  }),
];
