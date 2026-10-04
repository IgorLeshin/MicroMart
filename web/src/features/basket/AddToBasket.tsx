import { useState } from 'react';
import { Link } from 'react-router-dom';
import { loginUrl } from '../auth/authUrls';
import { useAuthUser } from '../auth/useAuthUser';
import { useAddBasketItem } from './useBasket';

const QUANTITIES = [1, 2, 3, 4, 5, 6, 7, 8, 9, 10];

export function AddToBasket({ productId }: { productId: string }) {
  const { data: user, isPending } = useAuthUser();
  const [quantity, setQuantity] = useState(1);
  const add = useAddBasketItem();

  if (isPending) return null;

  if (!user?.isAuthenticated) {
    return (
      <a href={loginUrl()} className="text-sm font-medium text-blue-600 underline">
        Log in to add to basket
      </a>
    );
  }

  return (
    <div className="flex flex-wrap items-center gap-3">
      <label className="text-sm text-slate-700">
        Quantity{' '}
        <select
          value={quantity}
          onChange={(e) => setQuantity(Number(e.target.value))}
          className="rounded border border-slate-300 px-2 py-1"
        >
          {QUANTITIES.map((q) => (
            <option key={q} value={q}>
              {q}
            </option>
          ))}
        </select>
      </label>
      <button
        type="button"
        onClick={() => add.mutate({ productId, quantity })}
        disabled={add.isPending}
        className="rounded bg-blue-600 px-4 py-2 text-sm font-medium text-white disabled:opacity-50"
      >
        Add to basket
      </button>
      {/* Mounted up front: a live region inserted together with its text
          is often not announced by screen readers. */}
      <p role="status" className="text-sm text-green-700">
        {add.isSuccess && (
          <>
            Added to basket.{' '}
            <Link to="/basket" className="underline">
              View basket
            </Link>
          </>
        )}
      </p>
      {add.isError && (
        <p role="alert" className="text-sm text-red-600">
          {add.error.message}
        </p>
      )}
    </div>
  );
}
