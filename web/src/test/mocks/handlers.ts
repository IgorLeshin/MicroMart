import { http, HttpResponse } from 'msw';
import type { components } from '../../shared/api/catalog';

type Product = components['schemas']['Product'];
type Category = components['schemas']['Category'];
type ProductInput = components['schemas']['ProductInput'];

export const categoryFixtures: Category[] = [
  { id: '11111111-1111-1111-1111-111111111111', name: 'Books' },
  { id: '22222222-2222-2222-2222-222222222222', name: 'Electronics' },
];

export const productFixtures: Product[] = [
  {
    id: '33333333-3333-3333-3333-333333333333',
    name: 'Clean Code',
    description: 'A handbook of agile software craftsmanship.',
    price: { amount: '29.90', currency: 'EUR' },
    imageUrl: 'https://example.test/images/clean-code.jpg',
    categoryId: categoryFixtures[0].id,
    isVisible: true,
  },
  {
    id: '44444444-4444-4444-4444-444444444444',
    name: 'Mechanical Keyboard',
    description: 'A tactile mechanical keyboard for developers.',
    price: { amount: '89.00', currency: 'EUR' },
    imageUrl: 'https://example.test/images/keyboard.jpg',
    categoryId: categoryFixtures[1].id,
    isVisible: true,
  },
];

export const authFixtures = {
  anonymous: { isAuthenticated: false, username: null, roles: [] },
  customer: { isAuthenticated: true, username: 'customer1', roles: ['customer'] },
  admin: { isAuthenticated: true, username: 'admin1', roles: ['admin'] },
};

export const handlers = [
  // The leading `*` matches any origin - required under msw/node (unlike
  // the browser Service Worker, Node has no implicit page origin to
  // resolve a bare '/path' against), and our client's baseUrl is anchored
  // to `window.location.origin` rather than left relative.
  http.get('*/api/v1/categories', () => HttpResponse.json(categoryFixtures)),

  // Default: anonymous. Tests that need a logged-in state override this
  // per-test via `server.use(...)`.
  http.get('*/bff/user', () => HttpResponse.json(authFixtures.anonymous)),
  http.get('*/bff/csrf', () => HttpResponse.json({ token: 'test-csrf-token' })),

  http.get('*/api/v1/products/:id', ({ params }) => {
    const product = productFixtures.find((p) => p.id === params.id);
    if (!product) {
      return HttpResponse.json(
        {
          type: 'about:blank',
          title: 'Not Found',
          status: 404,
          code: 'catalog.product.not_found',
          traceId: 'test-trace-id',
        },
        { status: 404 },
      );
    }
    return HttpResponse.json(product);
  }),

  http.get('*/api/v1/products', ({ request }) => {
    const url = new URL(request.url);
    const categoryId = url.searchParams.get('categoryId');
    const page = Number(url.searchParams.get('page') ?? '1');
    const pageSize = Number(url.searchParams.get('pageSize') ?? '20');

    const filtered = categoryId
      ? productFixtures.filter((p) => p.categoryId === categoryId)
      : productFixtures;
    const start = (page - 1) * pageSize;

    return HttpResponse.json({
      items: filtered.slice(start, start + pageSize),
      page,
      pageSize,
      total: filtered.length,
    });
  }),

  // Defaults for the admin mutations - happy path only. Tests that need a
  // failure (403, 404, 500, ...) override these per-test via `server.use`,
  // same pattern as the read endpoints above.
  http.post('*/api/v1/products', async ({ request }) => {
    const body = (await request.json()) as ProductInput;
    const created: Product = { id: 'new-product-id', isVisible: true, ...body };
    return HttpResponse.json(created, { status: 201 });
  }),

  http.put('*/api/v1/products/:id', async ({ params, request }) => {
    const existing = productFixtures.find((p) => p.id === params.id);
    if (!existing) {
      return HttpResponse.json(
        {
          type: 'about:blank',
          title: 'Not Found',
          status: 404,
          code: 'catalog.product.not_found',
          traceId: 'test-trace-id',
        },
        { status: 404 },
      );
    }
    const body = (await request.json()) as ProductInput;
    return HttpResponse.json({ ...existing, ...body });
  }),

  http.post('*/api/v1/products/:id/hide', ({ params }) => {
    const existing = productFixtures.find((p) => p.id === params.id);
    if (!existing) {
      return HttpResponse.json(
        {
          type: 'about:blank',
          title: 'Not Found',
          status: 404,
          code: 'catalog.product.not_found',
          traceId: 'test-trace-id',
        },
        { status: 404 },
      );
    }
    return new HttpResponse(null, { status: 204 });
  }),

  // No `useShowProduct` hook or "unhide" UI exists yet (a deliberately
  // accepted gap - GET /products only lists visible products, so a hidden
  // one has no admin-list entry to un-hide from) - this stub is
  // pre-provisioned for when that flow gets built.
  http.post('*/api/v1/products/:id/show', ({ params }) => {
    const existing = productFixtures.find((p) => p.id === params.id);
    if (!existing) {
      return HttpResponse.json(
        {
          type: 'about:blank',
          title: 'Not Found',
          status: 404,
          code: 'catalog.product.not_found',
          traceId: 'test-trace-id',
        },
        { status: 404 },
      );
    }
    return new HttpResponse(null, { status: 204 });
  }),
];
