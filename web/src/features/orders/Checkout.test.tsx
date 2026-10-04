import { screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { HttpResponse, http } from 'msw';
import { Route, Routes } from 'react-router-dom';
import { beforeEach, describe, expect, it } from 'vitest';
import { BasketPage } from '../basket/BasketPage';
import { resetBasket } from '../../test/mocks/basketHandlers';
import { productFixtures } from '../../test/mocks/handlers';
import { createOrderKeys, storedOrders } from '../../test/mocks/orderHandlers';
import { server } from '../../test/mocks/server';
import { renderWithProviders } from '../../test/renderWithProviders';
import { signInAs } from '../../test/signInAs';

const book = productFixtures[0];
const unavailable503 = () =>
  HttpResponse.json(
    { type: 'about:blank', title: 'Unavailable', status: 503, code: 'x', traceId: 't' },
    { status: 503 },
  );

function renderBasket() {
  signInAs('customer');
  return renderWithProviders(
    <Routes>
      <Route path="/basket" element={<BasketPage />} />
      <Route path="/orders/:id" element={<p>Order page</p>} />
    </Routes>,
    { route: '/basket' },
  );
}

const placeOrder = async () =>
  userEvent.click(await screen.findByRole('button', { name: 'Place order' }));

describe('Checkout', () => {
  beforeEach(() => {
    resetBasket([{ productId: book.id, quantity: 1 }]);
  });

  it('places the order and opens its page', async () => {
    renderBasket();

    await placeOrder();

    expect(await screen.findByText('Order page')).toBeInTheDocument();
    expect(storedOrders()).toHaveLength(1);
  });

  it("shows Order's own words for a definitive refusal (422)", async () => {
    server.use(
      http.post('*/api/v1/orders', () =>
        HttpResponse.json(
          {
            type: 'about:blank',
            title: 'Business rule violation',
            status: 422,
            code: 'order.item.unavailable',
            detail: 'One or more basket items are no longer available.',
            traceId: 't',
          },
          { status: 422 },
        ),
      ),
    );
    renderBasket();

    await placeOrder();

    expect(await screen.findByRole('alert')).toHaveTextContent(
      'One or more basket items are no longer available.',
    );
  });

  it('retries a lost request with the same Idempotency-Key, so one order exists (FR-ORD-04)', async () => {
    let lostKey: string | null = null;
    server.use(
      http.post(
        '*/api/v1/orders',
        ({ request }) => {
          lostKey = request.headers.get('Idempotency-Key');
          return HttpResponse.error();
        },
        { once: true },
      ),
    );
    renderBasket();

    await placeOrder();

    expect(await screen.findByText('Order page', {}, { timeout: 3000 })).toBeInTheDocument();
    expect(storedOrders()).toHaveLength(1);
    expect(lostKey).not.toBeNull();
    expect(createOrderKeys()).toEqual([lostKey]);
  });

  it('keeps the key after a 5xx - the next click replays, it does not place a second order', async () => {
    let failing = true;
    const seenKeys: (string | null)[] = [];
    server.use(
      http.post('*/api/v1/orders', ({ request }) => {
        seenKeys.push(request.headers.get('Idempotency-Key'));
        return failing ? unavailable503() : undefined; // undefined: fall through to the mock Order
      }),
    );
    renderBasket();
    await placeOrder();
    expect(await screen.findByRole('alert', {}, { timeout: 3000 })).toHaveTextContent(
      'may have been placed',
    );

    failing = false;
    await placeOrder();

    expect(await screen.findByText('Order page')).toBeInTheDocument();
    expect(new Set(seenKeys).size).toBe(1);
  });

  it('starts a new attempt when the basket changes after a failed one', async () => {
    const seenKeys: (string | null)[] = [];
    let failing = true;
    server.use(
      http.post('*/api/v1/orders', ({ request }) => {
        seenKeys.push(request.headers.get('Idempotency-Key'));
        return failing ? unavailable503() : undefined;
      }),
    );
    renderBasket();
    await placeOrder();
    await screen.findByRole('alert', {}, { timeout: 3000 });

    await userEvent.click(screen.getByRole('button', { name: `Increase ${book.name}` }));
    await screen.findByText('Quantity: 2');
    failing = false;
    await placeOrder();

    await screen.findByText('Order page');
    expect(seenKeys[0]).not.toBe(seenKeys[seenKeys.length - 1]);
  });

  it('tells the customer to look in My orders when the order may exist but no answer came', async () => {
    server.use(
      http.post('*/api/v1/orders', () => {
        resetBasket(); // Order did place it and clear the basket; the answer was lost
        return HttpResponse.error();
      }),
    );
    renderBasket();

    await placeOrder();

    expect(
      await screen.findByText('Your basket is empty.', {}, { timeout: 3000 }),
    ).toBeInTheDocument();
    expect(await screen.findByRole('link', { name: 'My orders' })).toHaveAttribute(
      'href',
      '/orders',
    );
  });
});
