import { useId } from 'react';
import { Link } from 'react-router-dom';
import { formatMoney } from '../../shared/money';
import type { BasketItem, Money } from './basketTypes';
import { useRemoveBasketItem, useSetBasketItemQuantity } from './useBasket';

// Contract bounds for one basket line (SetBasketItemQuantityInput).
const MIN_QUANTITY = 1;
const MAX_QUANTITY = 100;

interface Props {
  item: BasketItem;
  previousPrice: Money | undefined;
}

export function BasketItemRow({ item, previousPrice }: Props) {
  const setQuantity = useSetBasketItemQuantity();
  const remove = useRemoveBasketItem();
  const nameId = useId();
  const name = item.productName ?? 'Unknown product';
  const busy = setQuantity.isPending || remove.isPending;
  const error = setQuantity.error ?? remove.error;

  const changeBy = (delta: number) =>
    setQuantity.mutate({ productId: item.productId, quantity: item.quantity + delta });

  return (
    <li aria-labelledby={nameId} className="flex flex-wrap items-center justify-between gap-3 py-3">
      <div>
        <Link
          id={nameId}
          to={`/products/${item.productId}`}
          className="font-medium text-slate-900 underline"
        >
          {name}
        </Link>
        {item.isAvailable && item.unitPrice ? (
          <p className="text-sm text-slate-700">{formatMoney(item.unitPrice)}</p>
        ) : (
          <p className="text-sm font-medium text-red-600">No longer available</p>
        )}
        {previousPrice && (
          <p className="text-sm text-amber-700">Price changed, was {formatMoney(previousPrice)}</p>
        )}
        {error && (
          <p role="alert" className="text-sm text-red-600">
            {error.message}
          </p>
        )}
      </div>
      <div className="flex items-center gap-2">
        <button
          type="button"
          aria-label={`Decrease ${name}`}
          onClick={() => changeBy(-1)}
          disabled={busy || item.quantity <= MIN_QUANTITY}
          className="rounded border border-slate-300 px-2 disabled:opacity-50"
        >
          −
        </button>
        <span className="text-sm">Quantity: {item.quantity}</span>
        <button
          type="button"
          aria-label={`Increase ${name}`}
          onClick={() => changeBy(1)}
          disabled={busy || item.quantity >= MAX_QUANTITY}
          className="rounded border border-slate-300 px-2 disabled:opacity-50"
        >
          +
        </button>
        <button
          type="button"
          aria-label={`Remove ${name}`}
          onClick={() => remove.mutate(item.productId)}
          disabled={busy}
          className="text-sm text-red-600 underline disabled:opacity-50"
        >
          Remove
        </button>
      </div>
    </li>
  );
}
