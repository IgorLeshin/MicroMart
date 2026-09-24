import { HttpResponse, http } from 'msw';
import { beforeEach, describe, expect, it, vi } from 'vitest';
import { server } from '../../test/mocks/server';
import { clearCsrfToken, getCsrfToken } from './csrf';

describe('csrf token cache', () => {
  beforeEach(() => {
    clearCsrfToken();
  });

  it('fetches a token from /bff/csrf', async () => {
    server.use(http.get('*/bff/csrf', () => HttpResponse.json({ token: 'abc123' })));

    await expect(getCsrfToken()).resolves.toBe('abc123');
  });

  it('caches the token across calls instead of refetching', async () => {
    const fetchToken = vi.fn(() => HttpResponse.json({ token: 'abc123' }));
    server.use(http.get('*/bff/csrf', fetchToken));

    await getCsrfToken();
    await getCsrfToken();

    expect(fetchToken).toHaveBeenCalledTimes(1);
  });

  it('refetches after clearCsrfToken', async () => {
    const fetchToken = vi.fn(() => HttpResponse.json({ token: 'abc123' }));
    server.use(http.get('*/bff/csrf', fetchToken));

    await getCsrfToken();
    clearCsrfToken();
    await getCsrfToken();

    expect(fetchToken).toHaveBeenCalledTimes(2);
  });

  it('self-heals after a fetch failure instead of caching the rejection forever', async () => {
    server.use(http.get('*/bff/csrf', () => HttpResponse.error()));

    await expect(getCsrfToken()).rejects.toThrow();

    server.use(http.get('*/bff/csrf', () => HttpResponse.json({ token: 'abc123' })));

    await expect(getCsrfToken()).resolves.toBe('abc123');
  });
});
