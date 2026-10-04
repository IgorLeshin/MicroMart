import { http, HttpResponse } from 'msw';
import type { components as InventoryComponents } from '../../shared/api/inventory';
import type { components as PaymentComponents } from '../../shared/api/payment';

type Reservation = InventoryComponents['schemas']['Reservation'];
type Payment = PaymentComponents['schemas']['Payment'];

// In-memory stand-ins for what the saga leaves in Inventory and Payment.
// Nothing stored means 404, as in the real services (docs/08, "Отсутствие
// данных — не ошибка").
let reservations: readonly Reservation[] = [];
let payments: readonly Payment[] = [];

export function resetSagaParticipants(): void {
  reservations = [];
  payments = [];
}

export function setReservation(orderId: string, status: Reservation['status']): void {
  const reservation: Reservation = {
    orderId,
    status,
    items: [{ productId: '33333333-3333-3333-3333-333333333333', quantity: 1 }],
    createdAt: '2026-10-04T12:00:01Z',
    updatedAt: '2026-10-04T12:00:01Z',
  };
  reservations = [...reservations.filter((r) => r.orderId !== orderId), reservation];
}

export function setPayment(
  orderId: string,
  status: Payment['status'],
  failureReason: Payment['failureReason'] = null,
): void {
  const payment: Payment = {
    id: '44444444-4444-4444-4444-444444444444',
    orderId,
    status,
    failureReason,
    amount: { amount: '29.90', currency: 'EUR' },
    createdAt: '2026-10-04T12:00:02Z',
    updatedAt: '2026-10-04T12:00:02Z',
  };
  payments = [...payments.filter((p) => p.orderId !== orderId), payment];
}

const notFound = (code: string) =>
  HttpResponse.json(
    { type: 'about:blank', title: 'Not Found', status: 404, code, traceId: 'test-trace-id' },
    { status: 404 },
  );

export const sagaParticipantHandlers = [
  http.get('*/api/v1/reservations/:orderId', ({ params }) => {
    const reservation = reservations.find((r) => r.orderId === params.orderId);
    return reservation
      ? HttpResponse.json(reservation)
      : notFound('inventory.reservation.not_found');
  }),

  http.get('*/api/v1/payments/:orderId', ({ params }) => {
    const payment = payments.find((p) => p.orderId === params.orderId);
    return payment ? HttpResponse.json(payment) : notFound('payment.not_found');
  }),
];
