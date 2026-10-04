import { ApiError } from '../../shared/api/client';

// FR-ORD-04, one Idempotency-Key per checkout attempt (docs/08). The key
// outlives the component that clicked (module state, not a ref): a basket
// refetch that comes back empty because the order *was* placed unmounts the
// checkout button, and the key must still be there for the retry or the
// next click. Two things end an attempt:
//   - a definitive answer from Order - 2xx, or a 4xx that says nothing was
//     created (not 408/429, which a proxy may send while Order still works);
//   - a change to the basket - replaying the old key would hand back an
//     order for the basket as it was, not as the customer now sees it.
// Anything else (network error, timeout, 5xx, empty 2xx) keeps the key.
let currentKey: string | null = null;

export function checkoutKey(): string {
  currentKey ??= newIdempotencyKey();
  return currentKey;
}

// RFC 9562 v4 UUID from crypto.getRandomValues. Not crypto.randomUUID: the
// browser offers that only in a secure context (HTTPS or localhost), and the
// local cluster is served as plain http://micromart.local - there it is
// undefined and checkout threw before sending anything (found live, PR-0093).
export function newIdempotencyKey(): string {
  const bytes = crypto.getRandomValues(new Uint8Array(16));
  bytes[6] = (bytes[6] & 0x0f) | 0x40; // version 4
  bytes[8] = (bytes[8] & 0x3f) | 0x80; // variant 10xx
  const hex = Array.from(bytes, (b) => b.toString(16).padStart(2, '0')).join('');
  return `${hex.slice(0, 8)}-${hex.slice(8, 12)}-${hex.slice(12, 16)}-${hex.slice(16, 20)}-${hex.slice(20)}`;
}

export function isDefinitive(error: unknown): boolean {
  if (!(error instanceof ApiError)) return false;
  const { status } = error.problem;
  return status < 500 && status !== 408 && status !== 429;
}

export function endCheckoutAttempt(): void {
  currentKey = null;
}
