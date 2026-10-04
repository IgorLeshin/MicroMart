import { afterEach, describe, expect, it, vi } from 'vitest';
import { ApiError } from '../../shared/api/client';
import {
  checkoutKey,
  endCheckoutAttempt,
  isDefinitive,
  newIdempotencyKey,
} from './checkoutAttempt';

const apiError = (status: number) =>
  new ApiError({ type: 'about:blank', title: 'E', status, code: 'c', traceId: 't' });

describe('checkout attempt', () => {
  it('keeps one key until the attempt ends', () => {
    const first = checkoutKey();
    expect(checkoutKey()).toBe(first);

    endCheckoutAttempt();

    expect(checkoutKey()).not.toBe(first);
  });

  it.each([400, 401, 404, 422])('treats %i as a definitive answer', (status) => {
    expect(isDefinitive(apiError(status))).toBe(true);
  });

  it.each([408, 429, 500, 502, 503, 504])('does not trust %i - the order may exist', (status) => {
    expect(isDefinitive(apiError(status))).toBe(false);
  });

  it('does not trust a network error', () => {
    expect(isDefinitive(new TypeError('Failed to fetch'))).toBe(false);
  });
});

describe('newIdempotencyKey', () => {
  afterEach(() => vi.unstubAllGlobals());

  const UUID_V4 = /^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/;

  // http://micromart.local is not a secure context, and browsers expose
  // crypto.randomUUID only in secure contexts - found in the live run.
  it('makes a v4 UUID without crypto.randomUUID (plain-HTTP origin)', () => {
    vi.stubGlobal('crypto', { getRandomValues: crypto.getRandomValues.bind(crypto) });

    const first = newIdempotencyKey();

    expect(first).toMatch(UUID_V4);
    expect(newIdempotencyKey()).not.toBe(first);
  });
});
