import { useState, type ReactNode } from 'react';
import { Link } from 'react-router-dom';
import { formatMoney } from '../../../shared/money';
import { Pagination } from '../../../shared/Pagination';
import { ORDER_STATUSES, statusLabel } from '../../orders/orderStatus';
import type { OrderStatus } from '../../orders/orderTypes';
import { useOrders } from '../../orders/useOrders';

// Every user's orders (FR-ORD-08, FR-WEB-04); RequireAdmin guards the route,
// Order itself answers 403 to scope=all for anyone else.
export function AdminOrdersPage() {
  const [status, setStatus] = useState<OrderStatus | undefined>();
  const [page, setPage] = useState(1);
  const orders = useOrders({ scope: 'all', status, page });

  const onStatusChange = (value: string) => {
    // "" (All) and anything not an OrderStatus both mean no filter.
    setStatus(ORDER_STATUSES.find((s) => s === value));
    setPage(1);
  };

  return (
    <main className="mx-auto max-w-5xl px-4 py-8">
      <h1 className="text-2xl font-semibold text-slate-900">All orders</h1>
      <label className="mt-4 flex items-center gap-2 text-sm">
        Status
        <select
          value={status ?? ''}
          onChange={(e) => onStatusChange(e.target.value)}
          className="rounded border border-slate-300 px-2 py-1"
        >
          <option value="">All</option>
          {ORDER_STATUSES.map((s) => (
            <option key={s} value={s}>
              {s}
            </option>
          ))}
        </select>
      </label>
      <OrderList orders={orders} page={page} onPageChange={setPage} />
    </main>
  );
}

interface OrderListProps {
  orders: ReturnType<typeof useOrders>;
  page: number;
  onPageChange: (page: number) => void;
}

function OrderList({ orders, page, onPageChange }: OrderListProps): ReactNode {
  if (orders.isPending) return <p role="status">Loading orders…</p>;

  if (orders.isError)
    return (
      <p role="alert" className="mt-4 text-red-600">
        Failed to load orders.
      </p>
    );

  const { items, total, pageSize } = orders.data;
  if (items.length === 0) return <p className="mt-4">No orders.</p>;

  return (
    <>
      <ul className="mt-4 divide-y divide-slate-200">
        {items.map((order) => (
          <li key={order.id} className="flex flex-wrap items-center justify-between gap-3 py-3">
            <div>
              <Link
                to={`/admin/orders/${order.id}`}
                className="font-medium text-blue-600 underline"
              >
                Order {order.id.slice(0, 8)}
              </Link>
              <p className="text-sm text-slate-600">{new Date(order.createdAt).toLocaleString()}</p>
            </div>
            <span className="text-sm text-slate-600">User {order.userId.slice(0, 8)}</span>
            <span className="text-sm font-medium">{statusLabel(order)}</span>
            <span className="text-sm">{formatMoney(order.totalAmount)}</span>
          </li>
        ))}
      </ul>
      <Pagination
        page={page}
        totalPages={Math.max(1, Math.ceil(total / pageSize))}
        onPageChange={onPageChange}
      />
    </>
  );
}
