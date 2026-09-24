import { useAuthUser } from './useAuthUser';

// /bff/login and /bff/logout are full-page browser navigations (Gateway's
// own comment on AuthEndpoints.cs), not fetch/XHR calls - plain <a> hrefs,
// not React Router links or onClick handlers.
function loginUrl(): string {
  const returnTo = window.location.pathname + window.location.search;
  return `/bff/login?returnUrl=${encodeURIComponent(returnTo)}`;
}

function logoutUrl(): string {
  const returnTo = window.location.pathname + window.location.search;
  return `/bff/logout?returnUrl=${encodeURIComponent(returnTo)}`;
}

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
