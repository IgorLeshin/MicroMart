import { Link } from 'react-router-dom';
import { useAuthUser } from '../auth/useAuthUser';
import { useBasket } from './useBasket';

export function BasketNavLink() {
  const { data: user } = useAuthUser();
  const signedIn = user?.isAuthenticated === true;
  const { data: basket } = useBasket(signedIn);

  if (!signedIn) return null;

  // No count until the basket is known: "(0)" while loading or after a
  // failed read would state something that isn't true.
  const units = basket?.items.reduce((total, item) => total + item.quantity, 0);
  return (
    <Link to="/basket" className="text-sm font-medium text-blue-600 underline">
      {units === undefined ? 'Basket' : `Basket (${units})`}
    </Link>
  );
}
