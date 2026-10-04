// /bff/login and /bff/logout are full-page browser navigations (Gateway's
// own comment on AuthEndpoints.cs), not fetch/XHR calls - plain <a> hrefs,
// not React Router links or onClick handlers.
export function loginUrl(): string {
  const returnTo = window.location.pathname + window.location.search;
  return `/bff/login?returnUrl=${encodeURIComponent(returnTo)}`;
}

export function logoutUrl(): string {
  const returnTo = window.location.pathname + window.location.search;
  return `/bff/logout?returnUrl=${encodeURIComponent(returnTo)}`;
}
