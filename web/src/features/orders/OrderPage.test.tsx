import { screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { HttpResponse, http } from 'msw';
import { Route, Routes } from 'react-router-dom';
import { describe, expect, it } from 'vitest';
import { makeOrder, resetOrders, setOrderStatus } from '../../test/mocks/orderHandlers';
import { server } from '../../test/mocks/server';
import { renderWithProviders } from '../../test/renderWithProviders';
import { signInAs } from '../../test/signInAs';
import { OrderPage } from './OrderPage';

function renderOrder(id: string) {
  signInAs('customer');
  return renderWithProviders(
    <Routes>
      <Route path="/orders/:id" element={<OrderPage />} />
    </Routes>,
    { route: `/orders/${id}` },
  );
}

const status = () => screen.findByTestId('order-status');

describe('OrderPage', () => {
  it('shows the snapshot of the order', async () => {
    const order = makeOrder({ status: 'Paid' });
    resetOrders([order]);

    renderOrder(order.id);

    expect(await status()).toHaveTextContent('Paid');
    expect(screen.getByText('Clean Code')).toBeInTheDocument();
    expect(screen.getByText(/Total/)).toHaveTextContent('29.90');
  });

  it('follows the saga by itself while the order is in flight', async () => {
    const order = makeOrder({ status: 'Created' });
    resetOrders([order]);
    renderOrder(order.id);
    expect(await status()).toHaveTextContent('Created');

    setOrderStatus(order.id, 'Confirmed');

    expect(await screen.findByText('Confirmed', {}, { timeout: 4000 })).toBeInTheDocument();
  });

  it('lets the customer cancel a Paid order and shows the reason', async () => {
    const order = makeOrder({ status: 'Paid' });
    resetOrders([order]);
    renderOrder(order.id);

    await userEvent.click(await screen.findByRole('button', { name: 'Cancel order' }));

    expect(await screen.findByText('Cancelled (CustomerRequest)')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Cancel order' })).not.toBeInTheDocument();
  });

  it('offers no cancel for a Completed order', async () => {
    const order = makeOrder({ status: 'Completed' });
    resetOrders([order]);
    renderOrder(order.id);

    await status();
    expect(screen.queryByRole('button', { name: 'Cancel order' })).not.toBeInTheDocument();
  });

  it("shows Order's refusal when the order moved on meanwhile (409)", async () => {
    const order = makeOrder({ status: 'Paid' });
    resetOrders([order]);
    server.use(
      http.post('*/api/v1/orders/:id/cancel', () =>
        HttpResponse.json(
          {
            type: 'about:blank',
            title: 'Conflict',
            status: 409,
            code: 'order.status.invalid_transition',
            detail: 'Order is Completed.',
            traceId: 't',
          },
          { status: 409 },
        ),
      ),
    );
    renderOrder(order.id);

    await userEvent.click(await screen.findByRole('button', { name: 'Cancel order' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('Order is Completed.');
  });

  it('says when the order does not exist', async () => {
    renderOrder('00000000-0000-0000-0000-000000000000');

    expect(await screen.findByRole('alert')).toHaveTextContent('Order not found.');
  });
});
