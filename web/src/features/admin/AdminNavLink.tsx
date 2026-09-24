import { Link } from 'react-router-dom';
import { useAuthUser } from '../auth/useAuthUser';

export function AdminNavLink() {
  const { data } = useAuthUser();

  if (!data?.roles.includes('admin')) {
    return null;
  }

  return (
    <Link to="/admin/products" className="text-sm font-medium text-slate-700 underline">
      Admin
    </Link>
  );
}
