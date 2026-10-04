import { useState, type ReactNode } from 'react';
import { Link } from 'react-router-dom';
import { formatMoney } from '../../shared/money';
import { Pagination } from '../../shared/Pagination';
import { loginUrl } from '../auth/authUrls';
import { useAuthUser } from '../auth/useAuthUser';
import { statusLabel } from './orderStatus';
import { useOrders } from './useOrders';

export function MyOrdersPage() {
  const { data: user, isPending: authPending } = useAuthUser();
  const signedIn = user?.isAuthenticated === true;
  const [page, setPage] = useState(1);
  const orders = useOrders({ scope: 'mine', page }, signedIn);

  if (authPending)
    return (
      <Shell>
        <p role="status">Loading…</p>
      </Shell>
    );

  if (!signedIn) {
    return (
      <Shell>
        <p>
          <a href={loginUrl()} className="text-blue-600 underline">
            Log in
          </a>{' '}
          to see your orders.
        </p>
      </Shell>
    );
  }

  if (orders.isPending)
    return (
      <Shell>
        <p role="status">Loading orders…</p>
      </Shell>
    );

  if (orders.isError) {
    return (
      <Shell>
        <p role="alert" className="text-red-600">
          Failed to load your orders.
        </p>
      </Shell>
    );
  }

  const { items, total, pageSize } = orders.data;
  if (items.length === 0)
    return (
      <Shell>
        <p>You have no orders yet.</p>
      </Shell>
    );

  return (
    <Shell>
      <ul className="mt-4 divide-y divide-slate-200">
        {items.map((order) => (
          <li key={order.id} className="flex flex-wrap items-center justify-between gap-3 py-3">
            <div>
              <Link to={`/orders/${order.id}`} className="font-medium text-blue-600 underline">
                Order {order.id.slice(0, 8)}
              </Link>
              <p className="text-sm text-slate-600">{new Date(order.createdAt).toLocaleString()}</p>
            </div>
            <span className="text-sm font-medium">{statusLabel(order)}</span>
            <span className="text-sm">{formatMoney(order.totalAmount)}</span>
          </li>
        ))}
      </ul>
      <Pagination
        page={page}
        totalPages={Math.max(1, Math.ceil(total / pageSize))}
        onPageChange={setPage}
      />
    </Shell>
  );
}

function Shell({ children }: { children: ReactNode }) {
  return (
    <main className="mx-auto max-w-3xl px-4 py-8">
      <h1 className="text-2xl font-semibold text-slate-900">My orders</h1>
      {children}
    </main>
  );
}
