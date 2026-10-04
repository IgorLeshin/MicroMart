import createClient from 'openapi-fetch';
import type { components, paths } from './catalog';
import type { paths as BasketPaths } from './basket';
import type { paths as InventoryPaths } from './inventory';
import type { paths as OrderPaths } from './order';
import type { paths as PaymentPaths } from './payment';
import { clearCsrfToken, getCsrfToken } from './csrf';

const MUTATING_METHODS = new Set(['POST', 'PUT', 'PATCH', 'DELETE']);

// One client per service contract (ADR-0018: types generated from each
// docs/api/*.openapi.yaml), all through the same origin and the same
// Gateway session - only the generated `paths` type differs.
function createApiClient<Paths extends object>() {
  const client = createClient<Paths>({
    // openapi-fetch builds an absolute URL internally, so a bare '/api/v1'
    // isn't enough outside the browser's own relative-URL resolution (e.g.
    // in jsdom tests) - anchoring it to the current origin keeps it
    // same-origin (NFR-ARC-02: only ever talk to this app's own origin,
    // which proxies to the Gateway) while still resolving everywhere this
    // runs.
    baseUrl: `${window.location.origin}/api/v1`,
    // createClient captures `fetch` by reference at call time. This module
    // is imported (and the client created) before MSW's `server.listen()`
    // patches the global in test setup, so a plain `globalThis.fetch`
    // default here would lock in the pre-patch, real fetch. Resolving it
    // dynamically on every call picks up MSW's patched version instead.
    fetch: (...args: Parameters<typeof fetch>) => globalThis.fetch(...args),
    // The Gateway's session cookie (mm.session, httpOnly) is how it knows
    // who's calling (ADR-0014) - without this, every request goes out
    // cookie-less and looks anonymous no matter who's logged in.
    credentials: 'include',
  });

  client.use({
    // Echoes the token from GET /bff/csrf back as a header, which is what
    // the Gateway's antiforgery check validates against the mm.csrf cookie
    // (double-submit pattern) - required on every mutating /api/v1 call or
    // the Gateway rejects it with 403 gateway.csrf.invalid.
    async onRequest({ request }) {
      if (MUTATING_METHODS.has(request.method)) {
        request.headers.set('X-CSRF-TOKEN', await getCsrfToken());
      }
    },
    onResponse({ request, response }) {
      if (response.status === 403 && MUTATING_METHODS.has(request.method)) {
        clearCsrfToken();
      }
    },
  });

  return client;
}

export const catalogClient = createApiClient<paths>();
export const basketClient = createApiClient<BasketPaths>();
export const orderClient = createApiClient<OrderPaths>();
export const inventoryClient = createApiClient<InventoryPaths>();
export const paymentClient = createApiClient<PaymentPaths>();

export type ProblemDetails = components['schemas']['ProblemDetails'];

export class ApiError extends Error {
  readonly problem: ProblemDetails;

  // A 4xx detail is written for the caller (business rule, validation) and
  // is shown as is; a 5xx detail may describe server internals, so the user
  // gets a generic text and the full problem stays on `problem` (traceId).
  // Not every error body is ProblemDetails: a proxy in front of the Gateway
  // can answer with HTML or plain text, so the body is normalised against
  // the HTTP status (when the caller has it) instead of trusted blindly.
  constructor(body: unknown, httpStatus?: number) {
    const problem = toProblem(body, httpStatus);
    super(
      problem.status >= 500
        ? 'Something went wrong. Please try again.'
        : (problem.detail ?? problem.title),
    );
    this.problem = problem;
  }
}

function toProblem(body: unknown, httpStatus: number | undefined): ProblemDetails {
  if (
    typeof body === 'object' &&
    body !== null &&
    typeof (body as ProblemDetails).status === 'number'
  ) {
    return body as ProblemDetails;
  }
  return {
    type: 'about:blank',
    title: 'Unexpected response',
    status: httpStatus ?? 500,
    code: 'client.unexpected_response',
    traceId: '',
  };
}

// For background reads: a 4xx (no session, not allowed, bad request) will not
// heal by asking again, so only server and network failures are retried.
export function retryUnlessClientError(failureCount: number, error: Error): boolean {
  if (error instanceof ApiError && error.problem.status < 500) return false;
  return failureCount < 3;
}
