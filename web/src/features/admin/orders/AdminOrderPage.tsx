import { useQueryClient } from '@tanstack/react-query';
import type { ReactNode } from 'react';
import { Link, useParams } from 'react-router-dom';
import { ApiError } from '../../../shared/api/client';
import { formatMoney } from '../../../shared/money';
import { canBeCancelled, statusLabel } from '../../orders/orderStatus';
import type { Order } from '../../orders/orderTypes';
import { useCancelOrder } from '../../orders/useOrders';
import { PaymentSection, ReservationSection, SagaSection } from './AdminOrderSections';
import { adminOrderKey, useAdminOrderReads, useCompleteOrder } from './useAdminOrder';

export function AdminOrderPage() {
  const { id } = useParams();
  // keyed: action state must not follow the admin to another order
  return <Shell>{id && <AdminOrderView key={id} id={id} />}</Shell>;
}

// Order, saga, reservation and payment side by side (FR-WEB-04), all
// following the saga until it is final (docs/08, "Asynchronous statuses").
function AdminOrderView({ id }: { id: string }) {
  const { order, saga, reservation, payment } = useAdminOrderReads(id);

  if (order.isPending) return <p role="status">Loading order…</p>;

  // A failed later poll keeps what is shown; only a failed first read replaces it.
  if (order.data === undefined) {
    const notFound = order.error instanceof ApiError && order.error.problem.status === 404;
    return (
      <p role="alert" className="text-red-600">
        {notFound ? 'Order not found.' : 'Failed to load the order.'}
      </p>
    );
  }

  return (
    <>
      <OrderSummary order={order.data} />
      <div className="mt-6 grid gap-4 md:grid-cols-3">
        <SagaSection query={saga} />
        <ReservationSection query={reservation} />
        <PaymentSection query={payment} />
      </div>
    </>
  );
}

function OrderSummary({ order }: { order: Order }) {
  return (
    <>
      <h1 className="text-2xl font-semibold text-slate-900">Order {order.id.slice(0, 8)}</h1>
      <p className="mt-2" aria-live="polite">
        Status: <strong data-testid="order-status">{statusLabel(order)}</strong>
      </p>
      <p className="text-sm text-slate-600">
        User {order.userId} · placed {new Date(order.createdAt).toLocaleString()}
      </p>
      <ul className="mt-4 divide-y divide-slate-200">
        {order.items.map((item) => (
          <li key={item.productId} className="flex justify-between py-2">
            <span>{item.productName}</span>
            <span className="text-sm">
              {item.quantity} × {formatMoney(item.unitPrice)}
            </span>
          </li>
        ))}
      </ul>
      <p className="mt-4 font-semibold">Total: {formatMoney(order.totalAmount)}</p>
      <OrderActions order={order} />
    </>
  );
}

// Buttons are hints (docs/08, rule 1): Order decides and answers 409.
function OrderActions({ order }: { order: Order }) {
  const queryClient = useQueryClient();
  const complete = useCompleteOrder(order.id);
  const cancel = useCancelOrder(order.id);
  const busy = complete.isPending || cancel.isPending;
  // At most one error shows: each action clears the other's.
  const error = complete.error ?? cancel.error;

  const onComplete = () => {
    cancel.reset();
    complete.mutate();
  };
  const onCancel = () => {
    complete.reset();
    // Cancelling starts compensation: show the saga, reservation and
    // payment as they are now, not on the next poll.
    cancel.mutate(undefined, {
      onSuccess: () => queryClient.invalidateQueries({ queryKey: adminOrderKey(order.id) }),
    });
  };

  return (
    <>
      <div className="mt-4 flex gap-3">
        {order.status === 'Paid' && (
          <button
            type="button"
            onClick={onComplete}
            disabled={busy}
            className="rounded bg-blue-600 px-4 py-2 text-sm text-white disabled:opacity-50"
          >
            Complete order
          </button>
        )}
        {canBeCancelled(order.status) && (
          <button
            type="button"
            onClick={onCancel}
            disabled={busy}
            className="rounded border border-red-600 px-4 py-2 text-sm text-red-600 disabled:opacity-50"
          >
            Cancel order
          </button>
        )}
      </div>
      {error && (
        <p role="alert" className="mt-2 text-sm text-red-600">
          {error.message}
        </p>
      )}
    </>
  );
}

function Shell({ children }: { children: ReactNode }) {
  return (
    <main className="mx-auto max-w-5xl px-4 py-8">
      <Link to="/admin/orders" className="text-blue-600 underline">
        Back to all orders
      </Link>
      <div className="mt-4">{children}</div>
    </main>
  );
}
