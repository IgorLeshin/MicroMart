import type { UseQueryResult } from '@tanstack/react-query';
import { useId, type ReactNode } from 'react';
import type { components as InventoryComponents } from '../../../shared/api/inventory';
import type { components as PaymentComponents } from '../../../shared/api/payment';
import { formatMoney } from '../../../shared/money';
import type { OrderSaga } from './sagaState';

type Reservation = InventoryComponents['schemas']['Reservation'];
type Payment = PaymentComponents['schemas']['Payment'];

// Each section shows one context's own view from its own API (docs/08,
// rule 3): nothing here is computed from their combination.

export function SagaSection({ query }: { query: UseQueryResult<OrderSaga | null> }) {
  return (
    <Section
      title="Saga"
      query={query}
      empty="No saga for this order: it was closed before the saga orchestrator was introduced."
    >
      {(saga) => (
        <>
          <p>
            State: <strong data-testid="saga-state">{saga.state}</strong>
          </p>
          {saga.releasePending && (
            <p className="text-sm text-amber-700">
              release-reservation sent, reservation.released not received yet
            </p>
          )}
          {saga.refundPending && (
            <p className="text-sm text-amber-700">
              refund-payment sent, payment.refunded not received yet
            </p>
          )}
          <Times createdAt={saga.createdAt} updatedAt={saga.updatedAt} />
        </>
      )}
    </Section>
  );
}

export function ReservationSection({ query }: { query: UseQueryResult<Reservation | null> }) {
  return (
    <Section
      title="Reservation"
      query={query}
      empty="No reservation: the order has not reached Inventory yet, or stock was short (a rejection stores nothing)."
    >
      {(reservation) => (
        <>
          <p>
            Status: <strong>{reservation.status}</strong>
          </p>
          <ul className="mt-1 text-sm">
            {reservation.items.map((item) => (
              <li key={item.productId}>
                Product {item.productId.slice(0, 8)} × {item.quantity}
              </li>
            ))}
          </ul>
          <Times createdAt={reservation.createdAt} updatedAt={reservation.updatedAt} />
        </>
      )}
    </Section>
  );
}

export function PaymentSection({ query }: { query: UseQueryResult<Payment | null> }) {
  return (
    <Section
      title="Payment"
      query={query}
      empty="No payment yet: the charge may still be in progress (Payment records it only once the provider has answered, after all retries), the order has not been confirmed, or it was cancelled before the charge reached Payment."
    >
      {(payment) => (
        <>
          <p>
            Status:{' '}
            <strong>
              {payment.failureReason
                ? `${payment.status} (${payment.failureReason})`
                : payment.status}
            </strong>
          </p>
          <p className="text-sm">Amount: {formatMoney(payment.amount)}</p>
          <Times createdAt={payment.createdAt} updatedAt={payment.updatedAt} />
        </>
      )}
    </Section>
  );
}

interface SectionProps<T> {
  title: string;
  query: UseQueryResult<T | null>;
  empty: string;
  children: (data: T) => ReactNode;
}

function Section<T>({ title, query, empty, children }: SectionProps<T>) {
  const headingId = useId();
  return (
    <section aria-labelledby={headingId} className="rounded border border-slate-200 p-4">
      <h2 id={headingId} className="font-semibold text-slate-900">
        {title}
      </h2>
      {/* polite: these change by themselves while the saga moves */}
      <div className="mt-2" aria-live="polite">
        {query.data === null ? (
          <p className="text-sm text-slate-600">{empty}</p>
        ) : query.data !== undefined ? (
          // a failed later poll keeps the last answer on screen
          children(query.data)
        ) : query.isError ? (
          <p role="alert" className="text-red-600">
            {query.error.message}
          </p>
        ) : (
          <p role="status">Loading…</p>
        )}
      </div>
    </section>
  );
}

function Times({ createdAt, updatedAt }: { createdAt: string; updatedAt: string }) {
  return (
    <p className="mt-1 text-xs text-slate-500">
      Created {new Date(createdAt).toLocaleString()} · updated{' '}
      {new Date(updatedAt).toLocaleString()}
    </p>
  );
}
