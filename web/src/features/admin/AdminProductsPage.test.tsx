import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { HttpResponse, http } from 'msw';
import { describe, expect, it } from 'vitest';
import { productFixtures } from '../../test/mocks/handlers';
import { server } from '../../test/mocks/server';
import { renderWithProviders } from '../../test/renderWithProviders';
import { AdminProductsPage } from './AdminProductsPage';

describe('AdminProductsPage', () => {
  it('lists visible products, each with an edit link', async () => {
    renderWithProviders(<AdminProductsPage />);

    for (const product of productFixtures) {
      expect(await screen.findByText(product.name)).toBeInTheDocument();
    }
    expect(screen.getAllByRole('link', { name: 'Edit' })).toHaveLength(productFixtures.length);
  });

  it('hides a product and removes it from the list once refetched', async () => {
    renderWithProviders(<AdminProductsPage />);
    const target = productFixtures[0];
    await screen.findByText(target.name);

    server.use(
      http.get('*/api/v1/products', () =>
        HttpResponse.json({
          items: productFixtures.filter((p) => p.id !== target.id),
          page: 1,
          pageSize: 20,
          total: productFixtures.length - 1,
        }),
      ),
    );

    const user = userEvent.setup();
    await user.click(screen.getAllByRole('button', { name: 'Hide' })[0]);

    await waitFor(() => {
      expect(screen.queryByText(target.name)).not.toBeInTheDocument();
    });
  });

  it('clamps back to the last real page after hiding the only item on the current page', async () => {
    const hiddenIds = new Set<string>();
    server.use(
      http.get('*/api/v1/products', ({ request }) => {
        const page = Number(new URL(request.url).searchParams.get('page') ?? '1');
        const visible = productFixtures.filter((p) => !hiddenIds.has(p.id));
        return HttpResponse.json({
          items: visible.slice(page - 1, page),
          page,
          pageSize: 1,
          total: visible.length,
        });
      }),
      http.post('*/api/v1/products/:id/hide', ({ params }) => {
        hiddenIds.add(params.id as string);
        return new HttpResponse(null, { status: 204 });
      }),
    );

    renderWithProviders(<AdminProductsPage />);
    await screen.findByText(productFixtures[0].name);
    expect(screen.getByText('Page 1 of 2')).toBeInTheDocument();

    const user = userEvent.setup();
    await user.click(screen.getByRole('button', { name: 'Next' }));
    await screen.findByText(productFixtures[1].name);
    expect(screen.getByText('Page 2 of 2')).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Hide' }));

    await waitFor(() => {
      expect(screen.getByText('Page 1 of 1')).toBeInTheDocument();
    });
    expect(screen.getByText(productFixtures[0].name)).toBeInTheDocument();
  });

  it('shows an error banner if hiding a product fails', async () => {
    server.use(
      http.post('*/api/v1/products/:id/hide', () =>
        HttpResponse.json(
          { type: 'about:blank', title: 'Error', status: 500, code: 'catalog.error', traceId: 't' },
          { status: 500 },
        ),
      ),
    );

    renderWithProviders(<AdminProductsPage />);
    await screen.findByText(productFixtures[0].name);

    const user = userEvent.setup();
    await user.click(screen.getAllByRole('button', { name: 'Hide' })[0]);

    expect(await screen.findByRole('alert')).toBeInTheDocument();
  });
});
