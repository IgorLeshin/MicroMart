import { Link } from 'react-router-dom';
import { useAuthUser } from '../auth/useAuthUser';

export function OrdersNavLink() {
  const { data: user } = useAuthUser();
  if (!user?.isAuthenticated) return null;

  return (
    <Link to="/orders" className="text-sm font-medium text-blue-600 underline">
      My orders
    </Link>
  );
}
