import { screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import { currentBasket } from '../../test/mocks/basketHandlers';
import { productFixtures } from '../../test/mocks/handlers';
import { renderWithProviders } from '../../test/renderWithProviders';
import { signInAs } from '../../test/signInAs';
import { AddToBasket } from './AddToBasket';

const product = productFixtures[0];

describe('AddToBasket', () => {
  it('asks an anonymous visitor to log in first', async () => {
    renderWithProviders(<AddToBasket productId={product.id} />);

    expect(
      await screen.findByRole('link', { name: 'Log in to add to basket' }),
    ).toBeInTheDocument();
  });

  it('adds the chosen quantity to the basket', async () => {
    signInAs('customer');
    renderWithProviders(<AddToBasket productId={product.id} />);

    await userEvent.selectOptions(await screen.findByLabelText('Quantity'), '2');
    await userEvent.click(screen.getByRole('button', { name: 'Add to basket' }));

    expect(await screen.findByRole('status')).toHaveTextContent('Added to basket');
    expect(currentBasket().items).toEqual([
      expect.objectContaining({ productId: product.id, quantity: 2 }),
    ]);
  });
});
