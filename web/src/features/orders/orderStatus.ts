import type { Order, OrderStatus } from './orderTypes';

// UI hints only (docs/08, "Rules from a DDD point of view"): Order decides every
// transition and answers 409 when one is not allowed; these just decide
// what to offer and when to keep asking.

// The saga still moves these by itself (FR-ORD-02); Paid waits for an admin.
const IN_FLIGHT: readonly OrderStatus[] = ['Created', 'Confirmed'];
// FR-ORD-06: a customer may cancel up to Paid.
const CANCELLABLE: readonly OrderStatus[] = ['Created', 'Confirmed', 'Paid'];

export const ORDER_POLL_INTERVAL_MS = 2000;

// Every OrderStatus in lifecycle order, for filters (FR-ORD-08).
export const ORDER_STATUSES: readonly OrderStatus[] = [
  'Created',
  'Confirmed',
  'Paid',
  'Completed',
  'Cancelled',
];

export function isInFlight(status: OrderStatus): boolean {
  return IN_FLIGHT.includes(status);
}

export function canBeCancelled(status: OrderStatus): boolean {
  return CANCELLABLE.includes(status);
}

// Domain words as they are (same in logs and traces), reason in brackets.
export function statusLabel(order: Pick<Order, 'status' | 'cancellationReason'>): string {
  return order.cancellationReason ? `${order.status} (${order.cancellationReason})` : order.status;
}
