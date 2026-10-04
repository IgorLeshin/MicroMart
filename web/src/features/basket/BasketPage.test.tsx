import { screen, within } from '@testing-library/react';
import { HttpResponse, http } from 'msw';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import { makeUnavailable, resetBasket, setCatalogPrice } from '../../test/mocks/basketHandlers';
import { productFixtures } from '../../test/mocks/handlers';
import { server } from '../../test/mocks/server';
import { renderWithProviders } from '../../test/renderWithProviders';
import { signInAs } from '../../test/signInAs';
import { BasketPage } from './BasketPage';

const [book, keyboard] = productFixtures;

function rowFor(name: string) {
  return screen.getByRole('listitem', { name });
}

describe('BasketPage', () => {
  it('asks an anonymous visitor to log in', async () => {
    renderWithProviders(<BasketPage />);

    expect(await screen.findByRole('link', { name: 'Log in' })).toBeInTheDocument();
  });

  it('says so when the basket is empty', async () => {
    signInAs('customer');

    renderWithProviders(<BasketPage />);

    expect(await screen.findByText('Your basket is empty.')).toBeInTheDocument();
  });

  it('lists items with their current price and an estimated total', async () => {
    signInAs('customer');
    resetBasket([
      { productId: book.id, quantity: 2 },
      { productId: keyboard.id, quantity: 1 },
    ]);

    renderWithProviders(<BasketPage />);

    await screen.findByRole('listitem', { name: book.name });
    expect(within(rowFor(book.name)).getByText('Quantity: 2')).toBeInTheDocument();
    expect(screen.getByText(/Estimated total/)).toHaveTextContent('148.80');
  });

  it('changes the quantity', async () => {
    signInAs('customer');
    resetBasket([{ productId: book.id, quantity: 1 }]);
    renderWithProviders(<BasketPage />);

    await userEvent.click(await screen.findByRole('button', { name: `Increase ${book.name}` }));

    expect(await within(rowFor(book.name)).findByText('Quantity: 2')).toBeInTheDocument();
  });

  it('removes an item', async () => {
    signInAs('customer');
    resetBasket([{ productId: book.id, quantity: 1 }]);
    renderWithProviders(<BasketPage />);

    await userEvent.click(await screen.findByRole('button', { name: `Remove ${book.name}` }));

    expect(await screen.findByText('Your basket is empty.')).toBeInTheDocument();
  });

  it('clears the basket', async () => {
    signInAs('customer');
    resetBasket([
      { productId: book.id, quantity: 1 },
      { productId: keyboard.id, quantity: 1 },
    ]);
    renderWithProviders(<BasketPage />);

    await userEvent.click(await screen.findByRole('button', { name: 'Clear basket' }));

    expect(await screen.findByText('Your basket is empty.')).toBeInTheDocument();
  });

  it('marks an item that is no longer available (FR-BSK-05)', async () => {
    signInAs('customer');
    resetBasket([{ productId: book.id, quantity: 1 }]);
    makeUnavailable(book.id);

    renderWithProviders(<BasketPage />);

    expect(
      await within(await screen.findByRole('listitem', { name: book.name })).findByText(
        'No longer available',
      ),
    ).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Place order' })).toBeDisabled();
  });

  it('shows the old price when the catalog price changed since it was last seen (FR-BSK-05)', async () => {
    signInAs('customer');
    resetBasket([{ productId: book.id, quantity: 1 }]);
    renderWithProviders(<BasketPage />);
    await screen.findByRole('listitem', { name: book.name });

    setCatalogPrice(book.id, '31.00');
    await userEvent.click(screen.getByRole('button', { name: `Increase ${book.name}` }));

    expect(await within(rowFor(book.name)).findByText(/Price changed, was/)).toHaveTextContent(
      '29.90',
    );
  });

  it('shows the old price on the next visit after the catalog price changed', async () => {
    signInAs('customer');
    resetBasket([{ productId: book.id, quantity: 1 }]);
    const firstVisit = renderWithProviders(<BasketPage />);
    await screen.findByRole('listitem', { name: book.name });
    firstVisit.unmount();

    setCatalogPrice(book.id, '31.00');
    renderWithProviders(<BasketPage />);

    expect(
      await within(await screen.findByRole('listitem', { name: book.name })).findByText(
        /Price changed, was/,
      ),
    ).toHaveTextContent('29.90');
  });

  it('says so when clearing fails, without server details', async () => {
    signInAs('customer');
    resetBasket([{ productId: book.id, quantity: 1 }]);
    server.use(
      http.delete('*/api/v1/basket', () =>
        HttpResponse.json(
          {
            type: 'about:blank',
            title: 'Error',
            status: 500,
            detail: 'Npgsql: connection refused',
            code: 'error',
            traceId: 't',
          },
          { status: 500 },
        ),
      ),
    );
    renderWithProviders(<BasketPage />);

    await userEvent.click(await screen.findByRole('button', { name: 'Clear basket' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('Something went wrong');
    expect(screen.queryByText(/Npgsql/)).not.toBeInTheDocument();
  });
});
