import { Link } from 'react-router-dom';
import { useFakeProvider } from './useFakeProvider';

// Shown only where Payment has the switch (FR-WEB-06). Checks no role
// itself: AdminNavLink renders it for admins only - for anyone else the
// read would be a pointless 403.
export function DevToolsNavLink() {
  const { data } = useFakeProvider();
  if (!data) return null;

  return (
    <Link to="/admin/dev-tools" className="text-sm font-medium text-slate-700 underline">
      Dev tools
    </Link>
  );
}
