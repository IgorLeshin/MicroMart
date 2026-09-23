import createClient from 'openapi-fetch';
import type { components, paths } from './catalog';

export const catalogClient = createClient<paths>({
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
});

export type ProblemDetails = components['schemas']['ProblemDetails'];

export class ApiError extends Error {
  readonly problem: ProblemDetails;

  constructor(problem: ProblemDetails) {
    super(problem.detail ?? problem.title);
    this.problem = problem;
  }
}
