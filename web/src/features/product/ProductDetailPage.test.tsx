import { screen } from '@testing-library/react';
import { Route, Routes } from 'react-router-dom';
import { describe, expect, it } from 'vitest';
import { renderWithProviders } from '../../test/renderWithProviders';
import { productFixtures } from '../../test/mocks/handlers';
import { ProductDetailPage } from './ProductDetailPage';

function renderRoute(id: string) {
  return renderWithProviders(
    <Routes>
      <Route path="/products/:id" element={<ProductDetailPage />} />
    </Routes>,
    { route: `/products/${id}` },
  );
}

describe('ProductDetailPage', () => {
  it('renders the product', async () => {
    const product = productFixtures[0];
    renderRoute(product.id);

    expect(await screen.findByRole('heading', { name: product.name })).toBeInTheDocument();
    expect(screen.getByText(product.description)).toBeInTheDocument();
  });

  it('shows a not-found message for a missing product', async () => {
    renderRoute('00000000-0000-0000-0000-000000000000');

    expect(await screen.findByRole('alert')).toHaveTextContent('Product not found.');
  });
});
