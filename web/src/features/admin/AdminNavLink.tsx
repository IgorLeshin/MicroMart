import { Link } from 'react-router-dom';
import { useAuthUser } from '../auth/useAuthUser';
import { DevToolsNavLink } from './devtools/DevToolsNavLink';

export function AdminNavLink() {
  const { data } = useAuthUser();

  if (!data?.roles.includes('admin')) {
    return null;
  }

  // "All orders", not "Admin orders": the E2E finds the products link by
  // 'Admin', and Playwright matches role names as substrings.
  return (
    <>
      <Link to="/admin/products" className="text-sm font-medium text-slate-700 underline">
        Admin
      </Link>
      <Link to="/admin/orders" className="text-sm font-medium text-slate-700 underline">
        All orders
      </Link>
      <DevToolsNavLink />
    </>
  );
}
