import { loginUrl, logoutUrl } from './authUrls';
import { useAuthUser } from './useAuthUser';

export function AuthNav() {
  const { data, isPending } = useAuthUser();

  if (isPending) {
    return null;
  }

  if (!data?.isAuthenticated) {
    return (
      <a href={loginUrl()} className="text-sm font-medium text-blue-600 underline">
        Log in
      </a>
    );
  }

  return (
    <div className="flex items-center gap-3 text-sm">
      <span className="text-slate-700">
        {data.username}
        {data.roles.includes('admin') ? ' (admin)' : ''}
      </span>
      <a href={logoutUrl()} className="font-medium text-blue-600 underline">
        Log out
      </a>
    </div>
  );
}
