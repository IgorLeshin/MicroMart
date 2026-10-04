import type { ReactNode } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import { formatMoney, sumMoney } from '../../shared/money';
import { loginUrl } from '../auth/authUrls';
import { useAuthUser } from '../auth/useAuthUser';
import { CheckoutButton, CheckoutError } from '../orders/CheckoutButton';
import { useCreateOrder } from '../orders/useOrders';
import type { Basket } from './basketTypes';
import { BasketItemRow } from './BasketItemRow';
import { previousPrices } from './priceMemory';
import { useBasket, useClearBasket } from './useBasket';

interface Checkout {
  placeOrder: () => void;
  isPending: boolean;
  error: Error | null;
}

export function BasketPage() {
  const { data: user, isPending: authPending } = useAuthUser();
  const signedIn = user?.isAuthenticated === true;
  const basket = useBasket(signedIn);
  // Owned here, not by the button: a placed order empties the basket, which
  // unmounts the item list (and the button) while a retry may still be
  // running - the page must stay subscribed to see it finish.
  const createOrder = useCreateOrder();
  const navigate = useNavigate();
  const checkout: Checkout = {
    placeOrder: () =>
      createOrder.mutate(undefined, { onSuccess: (order) => navigate(`/orders/${order.id}`) }),
    isPending: createOrder.isPending,
    error: createOrder.error,
  };

  if (authPending)
    return (
      <PageShell>
        <p role="status">Loading…</p>
      </PageShell>
    );

  if (!signedIn) {
    return (
      <PageShell>
        <p>
          <a href={loginUrl()} className="text-blue-600 underline">
            Log in
          </a>{' '}
          to see your basket.
        </p>
      </PageShell>
    );
  }

  if (basket.isPending)
    return (
      <PageShell>
        <p role="status">Loading basket…</p>
      </PageShell>
    );

  if (basket.isError) {
    return (
      <PageShell>
        <p role="alert" className="text-red-600">
          Failed to load the basket.
        </p>
      </PageShell>
    );
  }

  return <BasketContents basket={basket.data} checkout={checkout} />;
}

function BasketContents({ basket, checkout }: { basket: Basket; checkout: Checkout }) {
  const clear = useClearBasket();
  const changes = previousPrices();

  if (basket.items.length === 0) {
    return (
      <PageShell>
        <p>Your basket is empty.</p>
        <CheckoutError error={checkout.error} />
        <Link to="/" className="text-blue-600 underline">
          Back to catalog
        </Link>
      </PageShell>
    );
  }

  const hasUnavailable = basket.items.some((i) => !i.isAvailable);
  const total = sumMoney(
    basket.items.flatMap((i) =>
      i.isAvailable && i.unitPrice ? [{ price: i.unitPrice, quantity: i.quantity }] : [],
    ),
  );

  return (
    <PageShell>
      <ul className="mt-4 divide-y divide-slate-200">
        {basket.items.map((item) => (
          <BasketItemRow
            key={item.productId}
            item={item}
            previousPrice={changes.get(item.productId)}
          />
        ))}
      </ul>
      {total && (
        <p className="mt-4 font-semibold text-slate-900">
          Estimated total: {formatMoney(total)}
          {hasUnavailable && (
            <span className="ml-2 text-sm font-normal text-slate-600">
              (excludes unavailable items)
            </span>
          )}
        </p>
      )}
      {clear.isError && (
        <p role="alert" className="mt-4 text-sm text-red-600">
          {clear.error.message}
        </p>
      )}
      <button
        type="button"
        onClick={() => clear.mutate()}
        disabled={clear.isPending}
        className="mt-4 text-sm text-red-600 underline disabled:opacity-50"
      >
        Clear basket
      </button>
      {/* Order would refuse it anyway (422 order.item.unavailable); the
          customer removes the item first. */}
      <CheckoutButton
        disabled={hasUnavailable}
        pending={checkout.isPending}
        onPlaceOrder={checkout.placeOrder}
      />
      <CheckoutError error={checkout.error} />
    </PageShell>
  );
}

function PageShell({ children }: { children: ReactNode }) {
  return (
    <main className="mx-auto max-w-3xl px-4 py-8">
      <h1 className="text-2xl font-semibold text-slate-900">Basket</h1>
      {children}
    </main>
  );
}
