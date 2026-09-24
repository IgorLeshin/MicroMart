import { HttpResponse, http } from 'msw';
import { describe, expect, it, vi } from 'vitest';
import { server } from '../../test/mocks/server';
import { clearCsrfToken } from './csrf';
import { catalogClient } from './client';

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
