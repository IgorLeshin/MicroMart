import type { ReactNode } from 'react';
import { Link, useParams } from 'react-router-dom';
import { ApiError } from '../../shared/api/client';
import { formatMoney } from '../../shared/money';
import { canBeCancelled, isInFlight, statusLabel } from './orderStatus';
import type { Order } from './orderTypes';
import { useCancelOrder, useOrder } from './useOrders';

export function OrderPage() {
  const { id } = useParams();
  const order = useOrder(id);

  if (order.isPending)
    return (
      <Shell title="Order">
        <p role="status">Loading order…</p>
      </Shell>
    );

  if (order.isError) {
    const notFound = order.error instanceof ApiError && order.error.problem.status === 404;
    return (
      <Shell title="Order">
        <p role="alert" className="text-red-600">
          {notFound ? 'Order not found.' : 'Failed to load the order.'}
        </p>
      </Shell>
    );
  }

  return (
    <Shell>
      {/* keyed: cancel state must not follow the customer to another order */}
      <OrderDetails key={order.data.id} order={order.data} />
    </Shell>
  );
}

function OrderDetails({ order }: { order: Order }) {
  const cancel = useCancelOrder(order.id);

  return (
    <>
      <h1 className="text-2xl font-semibold text-slate-900">Order {order.id.slice(0, 8)}</h1>
      <p className="mt-2" aria-live="polite">
        Status: <strong data-testid="order-status">{statusLabel(order)}</strong>
        {isInFlight(order.status) && (
          <span className="ml-2 text-sm text-slate-500">(updating automatically)</span>
        )}
      </p>
      <p className="text-sm text-slate-600">Placed {new Date(order.createdAt).toLocaleString()}</p>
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
      {canBeCancelled(order.status) && (
        <button
          type="button"
          onClick={() => cancel.mutate()}
          disabled={cancel.isPending}
          className="mt-4 rounded border border-red-600 px-4 py-2 text-sm text-red-600 disabled:opacity-50"
        >
          Cancel order
        </button>
      )}
      {cancel.isError && (
        <p role="alert" className="mt-2 text-sm text-red-600">
          {cancel.error.message}
        </p>
      )}
    </>
  );
}

function Shell({ children, title }: { children: ReactNode; title?: string }) {
  return (
    <main className="mx-auto max-w-3xl px-4 py-8">
      <Link to="/orders" className="text-blue-600 underline">
        Back to my orders
      </Link>
      <div className="mt-4">
        {title && <h1 className="text-2xl font-semibold text-slate-900">{title}</h1>}
        {children}
      </div>
    </main>
  );
}
