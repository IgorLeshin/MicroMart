import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { HttpResponse, http } from 'msw';
import { Route, Routes } from 'react-router-dom';
import { describe, expect, it } from 'vitest';
import { categoryFixtures, productFixtures } from '../../test/mocks/handlers';
import { server } from '../../test/mocks/server';
import { renderWithProviders } from '../../test/renderWithProviders';
import { AdminProductFormPage } from './AdminProductFormPage';
import { AdminProductsPage } from './AdminProductsPage';

function renderAtRoute(route: string) {
  return renderWithProviders(
    <Routes>
      <Route path="/admin/products" element={<AdminProductsPage />} />
      <Route path="/admin/products/new" element={<AdminProductFormPage />} />
      <Route path="/admin/products/:id/edit" element={<AdminProductFormPage />} />
    </Routes>,
    { route },
  );
}

describe('AdminProductFormPage', () => {
  it('creates a product and navigates back to the list', async () => {
    renderAtRoute('/admin/products/new');

    const user = userEvent.setup();
    await user.type(screen.getByLabelText('Name'), 'New Gadget');
    await user.type(screen.getByLabelText('Description'), 'A shiny new gadget.');
    await user.type(screen.getByLabelText('Price'), '19.99');
    await user.type(screen.getByLabelText('Image URL'), 'https://example.test/gadget.jpg');
    await user.selectOptions(await screen.findByLabelText('Category'), categoryFixtures[0].name);
    await user.click(screen.getByRole('button', { name: 'Create product' }));

    await waitFor(() => {
      expect(screen.getByRole('heading', { name: 'Manage products' })).toBeInTheDocument();
    });
  });

  it('prefills the form for an existing product and saves changes', async () => {
    const product = productFixtures[0];
    renderAtRoute(`/admin/products/${product.id}/edit`);

    expect(await screen.findByLabelText('Name')).toHaveValue(product.name);
    expect(screen.getByLabelText('Price')).toHaveValue(product.price.amount);

    const user = userEvent.setup();
    await user.clear(screen.getByLabelText('Name'));
    await user.type(screen.getByLabelText('Name'), 'Updated Name');
    await user.click(screen.getByRole('button', { name: 'Save changes' }));

    await waitFor(() => {
      expect(screen.getByRole('heading', { name: 'Manage products' })).toBeInTheDocument();
    });
  });

  it('shows a generic error banner (not a silent no-op) when the save fails without a parsed problem body', async () => {
    server.use(http.post('*/api/v1/products', () => HttpResponse.error()));

    renderAtRoute('/admin/products/new');

    const user = userEvent.setup();
    await user.type(screen.getByLabelText('Name'), 'New Gadget');
    await user.type(screen.getByLabelText('Description'), 'A shiny new gadget.');
    await user.type(screen.getByLabelText('Price'), '19.99');
    await user.type(screen.getByLabelText('Image URL'), 'https://example.test/gadget.jpg');
    await user.selectOptions(await screen.findByLabelText('Category'), categoryFixtures[0].name);
    await user.click(screen.getByRole('button', { name: 'Create product' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('Failed to save product.');
  });
});
