import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { http, HttpResponse } from 'msw';
import { describe, expect, it } from 'vitest';
import { renderWithProviders } from '../../test/renderWithProviders';
import { categoryFixtures, productFixtures } from '../../test/mocks/handlers';
import { server } from '../../test/mocks/server';
import { CatalogPage } from './CatalogPage';

describe('CatalogPage', () => {
  it('renders all products by default', async () => {
    renderWithProviders(<CatalogPage />);

    for (const product of productFixtures) {
      expect(await screen.findByText(product.name)).toBeInTheDocument();
    }
  });

  it('filters products by category', async () => {
    renderWithProviders(<CatalogPage />);
    await screen.findByText(productFixtures[0].name);

    const user = userEvent.setup();
    await user.selectOptions(screen.getByLabelText('Category'), categoryFixtures[1].name);

    await waitFor(() => {
      expect(screen.queryByText(productFixtures[0].name)).not.toBeInTheDocument();
    });
    expect(screen.getByText(productFixtures[1].name)).toBeInTheDocument();
  });

  it('paginates using the response total and pageSize', async () => {
    server.use(
      http.get('*/api/v1/products', ({ request }) => {
        const page = Number(new URL(request.url).searchParams.get('page') ?? '1');
        const item = page === 1 ? productFixtures[0] : productFixtures[1];
        return HttpResponse.json({ items: [item], page, pageSize: 1, total: 2 });
      }),
    );

    renderWithProviders(<CatalogPage />);
    await screen.findByText(productFixtures[0].name);
    expect(screen.getByText('Page 1 of 2')).toBeInTheDocument();

    const user = userEvent.setup();
    await user.click(screen.getByRole('button', { name: 'Next' }));

    await screen.findByText(productFixtures[1].name);
    expect(screen.queryByText(productFixtures[0].name)).not.toBeInTheDocument();
    expect(screen.getByText('Page 2 of 2')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Next' })).toBeDisabled();
  });

  it('replaces a stale product grid with the error banner on a later failed fetch', async () => {
    renderWithProviders(<CatalogPage />);
    await screen.findByText(productFixtures[0].name);

    server.use(
      http.get('*/api/v1/products', () =>
        HttpResponse.json(
          { type: 'about:blank', title: 'Error', status: 500, code: 'catalog.error', traceId: 't' },
          { status: 500 },
        ),
      ),
    );

    const user = userEvent.setup();
    await user.selectOptions(screen.getByLabelText('Category'), categoryFixtures[1].name);

    expect(await screen.findByRole('alert')).toBeInTheDocument();
    expect(screen.queryByText(productFixtures[0].name)).not.toBeInTheDocument();
  });
});
