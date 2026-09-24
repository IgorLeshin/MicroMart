interface CsrfTokenResponse {
  token: string;
}

async function fetchCsrfToken(): Promise<string> {
  const response = await fetch(`${window.location.origin}/bff/csrf`, {
    credentials: 'include',
  });
  if (!response.ok) {
    throw new Error(`Failed to fetch CSRF token: ${response.status}`);
  }
  const body = (await response.json()) as CsrfTokenResponse;
  return body.token;
}

// Cached for the page's lifetime (GET /bff/csrf also sets the mm.csrf
// cookie the Gateway validates the header against) - a fresh fetch is only
// needed once, unless the Gateway later rejects the token as stale (see
// clearCsrfToken).
let cachedToken: Promise<string> | null = null;

export function getCsrfToken(): Promise<string> {
  // A rejected promise is still non-null, so without the .catch reset below
  // a transient failure (e.g. Gateway briefly unreachable at page load)
  // would permanently wedge every future mutating call behind the same
  // dead promise for the rest of the page session - only a hard reload
  // would recover, not simply retrying the action.
  cachedToken ??= fetchCsrfToken().catch((error: unknown) => {
    cachedToken = null;
    throw error;
  });
  return cachedToken;
}

// Called after a 403 gateway.csrf.invalid so the next mutating call fetches
// a fresh token instead of retrying the one the Gateway just rejected.
export function clearCsrfToken(): void {
  cachedToken = null;
}
