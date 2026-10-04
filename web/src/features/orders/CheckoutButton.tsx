import { Link } from 'react-router-dom';
import { isDefinitive } from './checkoutAttempt';

interface Props {
  disabled: boolean;
  pending: boolean;
  onPlaceOrder: () => void;
}

export function CheckoutButton({ disabled, pending, onPlaceOrder }: Props) {
  return (
    <div className="mt-6">
      <button
        type="button"
        onClick={onPlaceOrder}
        disabled={disabled || pending}
        aria-busy={pending}
        className="rounded bg-blue-600 px-4 py-2 font-medium text-white disabled:opacity-50"
      >
        {pending ? 'Placing order…' : 'Place order'}
      </button>
    </div>
  );
}

// A definitive refusal (e.g. 422 empty basket) is Order's own words. Anything
// else - no answer, timeout, 5xx - means the order may well exist, so the
// customer is sent to look rather than told it failed (FR-ORD-04).
export function CheckoutError({ error }: { error: Error | null }) {
  if (!error) return null;

  return (
    <p role="alert" className="mt-2 text-sm text-red-600">
      {isDefinitive(error) ? (
        error.message
      ) : (
        <>
          We could not confirm your order. It may have been placed - check{' '}
          <Link to="/orders" className="underline">
            My orders
          </Link>{' '}
          before trying again.
        </>
      )}
    </p>
  );
}
