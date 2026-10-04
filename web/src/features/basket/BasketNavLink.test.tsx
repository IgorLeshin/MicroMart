import { screen } from '@testing-library/react';
import { HttpResponse, http } from 'msw';
import { describe, expect, it } from 'vitest';
import { resetBasket } from '../../test/mocks/basketHandlers';
import { productFixtures } from '../../test/mocks/handlers';
import { server } from '../../test/mocks/server';
import { renderWithProviders } from '../../test/renderWithProviders';
import { signInAs } from '../../test/signInAs';
import { AuthNav } from '../auth/AuthNav';
import { BasketNavLink } from './BasketNavLink';

describe('BasketNavLink', () => {
  it('shows the number of units in the basket to a signed-in user', async () => {
    signInAs('customer');
    resetBasket([
      { productId: productFixtures[0].id, quantity: 1 },
      { productId: productFixtures[1].id, quantity: 2 },
    ]);

    renderWithProviders(<BasketNavLink />);

    expect(await screen.findByRole('link', { name: 'Basket (3)' })).toHaveAttribute(
      'href',
      '/basket',
    );
  });

  it('is absent for an anonymous visitor', async () => {
    // AuthNav reads the same auth query - its "Log in" link means the
    // check has settled, so the absence below is not just "still loading".
    renderWithProviders(
      <>
        <AuthNav />
        <BasketNavLink />
      </>,
    );

    await screen.findByRole('link', { name: 'Log in' });
    expect(screen.queryByRole('link', { name: /Basket/ })).not.toBeInTheDocument();
  });

  it('shows no count when the basket could not be read', async () => {
    signInAs('customer');
    server.use(http.get('*/api/v1/basket', () => HttpResponse.json({}, { status: 500 })));

    renderWithProviders(<BasketNavLink />);

    expect(await screen.findByRole('link', { name: 'Basket' })).toBeInTheDocument();
  });
});
