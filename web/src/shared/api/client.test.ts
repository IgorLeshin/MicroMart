import { HttpResponse, http } from 'msw';
import { describe, expect, it, vi } from 'vitest';
import { server } from '../../test/mocks/server';
import { clearCsrfToken } from './csrf';
import { ApiError, basketClient, catalogClient } from './client';

const PRODUCT_ID = '33333333-3333-3333-3333-333333333333';

describe('catalogClient CSRF middleware', () => {
  it('does not fetch a CSRF token for a GET request', async () => {
    const csrfHandler = vi.fn(() => HttpResponse.json({ token: 'unused' }));
    server.use(
      http.get('*/bff/csrf', csrfHandler),
      http.get('*/api/v1/products/:id', () =>
        HttpResponse.json({ id: PRODUCT_ID }, { status: 404 }),
      ),
    );

    await catalogClient.GET('/products/{id}', { params: { path: { id: PRODUCT_ID } } });

    expect(csrfHandler).not.toHaveBeenCalled();
  });

  it('attaches the CSRF token header on a mutating request', async () => {
    clearCsrfToken();
    server.use(
      http.get('*/bff/csrf', () => HttpResponse.json({ token: 'header-token' })),
      http.post('*/api/v1/products/:id/hide', ({ request }) =>
        HttpResponse.json({ receivedHeader: request.headers.get('X-CSRF-TOKEN') }),
      ),
    );

    const { data } = await catalogClient.POST('/products/{id}/hide', {
      params: { path: { id: PRODUCT_ID } },
      parseAs: 'json',
    });

    expect((data as unknown as { receivedHeader: string | null }).receivedHeader).toBe(
      'header-token',
    );
  });

  it('discards the cached token after a 403 so the next call fetches a fresh one', async () => {
    clearCsrfToken();
    const csrfHandler = vi.fn(() => HttpResponse.json({ token: 'header-token' }));
    server.use(
      http.get('*/bff/csrf', csrfHandler),
      http.post('*/api/v1/products/:id/hide', () =>
        HttpResponse.json(
          {
            type: 'about:blank',
            title: 'Forbidden',
            status: 403,
            code: 'gateway.csrf.invalid',
            traceId: 't',
          },
          { status: 403 },
        ),
      ),
    );

    await catalogClient.POST('/products/{id}/hide', { params: { path: { id: PRODUCT_ID } } });
    await catalogClient.POST('/products/{id}/hide', { params: { path: { id: PRODUCT_ID } } });

    expect(csrfHandler).toHaveBeenCalledTimes(2);
  });
});

describe('every service client', () => {
  it('carries the CSRF header too, not only the catalog one', async () => {
    clearCsrfToken();
    server.use(
      http.get('*/bff/csrf', () => HttpResponse.json({ token: 'basket-token' })),
      http.delete('*/api/v1/basket', ({ request }) =>
        HttpResponse.json({ receivedHeader: request.headers.get('X-CSRF-TOKEN') }),
      ),
    );

    const { data } = await basketClient.DELETE('/basket', { parseAs: 'json' });

    expect((data as unknown as { receivedHeader: string | null }).receivedHeader).toBe(
      'basket-token',
    );
  });
});

describe('ApiError', () => {
  const problem = { type: 'about:blank', title: 'T', code: 'c', traceId: 't' };

  it('shows a 4xx detail as is', () => {
    expect(new ApiError({ ...problem, status: 422, detail: 'Basket is empty.' }).message).toBe(
      'Basket is empty.',
    );
  });

  it('hides a 5xx detail behind a generic text but keeps the problem', () => {
    const error = new ApiError({ ...problem, status: 500, detail: 'Npgsql: timeout' });

    expect(error.message).toBe('Something went wrong. Please try again.');
    expect(error.problem.detail).toBe('Npgsql: timeout');
  });

  it('turns a body that is not ProblemDetails into a generic error by HTTP status', () => {
    expect(new ApiError('<html>Bad gateway</html>', 502).message).toBe(
      'Something went wrong. Please try again.',
    );
    expect(new ApiError('<html>Bad gateway</html>', 502).problem.status).toBe(502);
    expect(new ApiError(undefined).problem.status).toBe(500);
  });
});
