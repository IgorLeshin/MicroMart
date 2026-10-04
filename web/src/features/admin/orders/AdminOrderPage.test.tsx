import { screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { HttpResponse, http } from 'msw';
import { Route, Routes } from 'react-router-dom';
import { describe, expect, it } from 'vitest';
import { makeOrder, resetOrders, setOrderStatus, setSaga } from '../../../test/mocks/orderHandlers';
import { setPayment, setReservation } from '../../../test/mocks/sagaParticipantHandlers';
import { server } from '../../../test/mocks/server';
import { renderWithProviders } from '../../../test/renderWithProviders';
import { signInAs } from '../../../test/signInAs';
import { AdminOrderPage } from './AdminOrderPage';

function renderOrder(id: string) {
  signInAs('admin');
  return renderWithProviders(
    <Routes>
      <Route path="/admin/orders/:id" element={<AdminOrderPage />} />
    </Routes>,
    { route: `/admin/orders/${id}` },
  );
}

const section = (name: string) => screen.findByRole('region', { name });
const orderStatus = () => screen.findByTestId('order-status');
const sagaState = (options?: { timeout: number }) => screen.findByTestId('saga-state', {}, options);

describe('AdminOrderPage', () => {
  it('shows the order, its saga, the reservation and the payment side by side', async () => {
    const order = makeOrder({ status: 'Paid' });
    resetOrders([order]);
    setSaga(order.id, 'Paid');
    setReservation(order.id, 'Reserved');
    setPayment(order.id, 'Succeeded');

    renderOrder(order.id);

    expect(await orderStatus()).toHaveTextContent('Paid');
    expect(await sagaState()).toHaveTextContent('Paid');
    expect(await within(await section('Reservation')).findByText('Reserved')).toBeInTheDocument();
    expect(await within(await section('Payment')).findByText('Succeeded')).toBeInTheDocument();
  });

  it('shows pending compensations and why a payment failed', async () => {
    const order = makeOrder({ status: 'Cancelled', cancellationReason: 'Timeout' });
    resetOrders([order]);
    setSaga(order.id, 'Compensating', { refundPending: true });
    setReservation(order.id, 'Released');
    setPayment(order.id, 'Failed', 'ProviderTimeout');

    renderOrder(order.id);

    expect(await orderStatus()).toHaveTextContent('Cancelled (Timeout)');
    expect(await sagaState()).toHaveTextContent('Compensating');
    const saga = await section('Saga');
    expect(within(saga).getByText(/refund-payment sent/)).toBeInTheDocument();
    expect(within(saga).queryByText(/release-reservation sent/)).not.toBeInTheDocument();
    const payment = await section('Payment');
    expect(await within(payment).findByText('Failed (ProviderTimeout)')).toBeInTheDocument();
  });

  it('treats a missing saga, reservation or payment as "not there yet", not as a failure', async () => {
    const order = makeOrder({ status: 'Created' });
    resetOrders([order]);

    renderOrder(order.id);

    expect(await within(await section('Saga')).findByText(/No saga/)).toBeInTheDocument();
    expect(
      await within(await section('Reservation')).findByText(/No reservation/),
    ).toBeInTheDocument();
    expect(await within(await section('Payment')).findByText(/No payment/)).toBeInTheDocument();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });

  // Payment stores the charge only once the provider has answered, after all
  // retries - a confirmed order can be mid-charge with no payment yet (found
  // live in phase 6.1: ~30 s in Timeout mode).
  it('says a missing payment may be a charge still in progress', async () => {
    const order = makeOrder({ status: 'Confirmed' });
    resetOrders([order]);

    renderOrder(order.id);

    expect(
      await within(await section('Payment')).findByText(/charge may still be in progress/),
    ).toBeInTheDocument();
  });

  it('follows the saga by itself until it is final', async () => {
    const order = makeOrder({ status: 'Created' });
    resetOrders([order]);
    setSaga(order.id, 'Reserving');
    renderOrder(order.id);
    expect(await sagaState()).toHaveTextContent('Reserving');

    setSaga(order.id, 'Charging');
    setReservation(order.id, 'Reserved');

    expect(await screen.findByText('Charging', {}, { timeout: 4000 })).toBeInTheDocument();
    expect(await screen.findByText('Reserved', {}, { timeout: 4000 })).toBeInTheDocument();
  }, 10_000);

  it('keeps asking after a failed first read of the saga', async () => {
    const order = makeOrder({ status: 'Created' });
    resetOrders([order]);
    setSaga(order.id, 'Reserving');
    server.use(
      http.get(
        '*/api/v1/orders/:id/saga',
        () => HttpResponse.json({ status: 503 }, { status: 503 }),
        { once: true },
      ),
    );
    renderOrder(order.id);
    expect(await within(await section('Saga')).findByRole('alert')).toBeInTheDocument();

    expect(await sagaState({ timeout: 4000 })).toHaveTextContent('Reserving');
  }, 10_000);

  it('follows the order when it has no saga', async () => {
    const order = makeOrder({ status: 'Created' });
    resetOrders([order]);
    renderOrder(order.id);
    expect(await orderStatus()).toHaveTextContent('Created');

    setOrderStatus(order.id, 'Confirmed');

    expect(await screen.findByText('Confirmed', {}, { timeout: 4000 })).toBeInTheDocument();
  }, 10_000);

  it('keeps showing what it has when a later poll fails', async () => {
    const order = makeOrder({ status: 'Created' });
    resetOrders([order]);
    setSaga(order.id, 'Reserving');
    renderOrder(order.id);
    expect(await orderStatus()).toHaveTextContent('Created');

    server.use(
      http.get('*/api/v1/orders/:id', () => HttpResponse.json({ status: 503 }, { status: 503 })),
    );
    setSaga(order.id, 'Charging');

    expect(await screen.findByText('Charging', {}, { timeout: 4000 })).toBeInTheDocument();
    expect(screen.getByTestId('order-status')).toHaveTextContent('Created');
  }, 10_000);

  it('completes a Paid order', async () => {
    const order = makeOrder({ status: 'Paid' });
    resetOrders([order]);
    setSaga(order.id, 'Paid');
    renderOrder(order.id);

    await userEvent.click(await screen.findByRole('button', { name: 'Complete order' }));

    expect(
      await screen.findByText('Completed', { selector: '[data-testid="order-status"]' }),
    ).toBeInTheDocument();
    expect(
      await screen.findByText('Completed', { selector: '[data-testid="saga-state"]' }),
    ).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Complete order' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Cancel order' })).not.toBeInTheDocument();
  });

  it('offers completion only for a Paid order', async () => {
    const order = makeOrder({ status: 'Confirmed' });
    resetOrders([order]);
    setSaga(order.id, 'Charging');
    renderOrder(order.id);

    await orderStatus();
    expect(screen.queryByRole('button', { name: 'Complete order' })).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Cancel order' })).toBeInTheDocument();
  });

  it('cancels an order on behalf of the customer', async () => {
    const order = makeOrder({ status: 'Paid' });
    resetOrders([order]);
    setSaga(order.id, 'Paid');
    renderOrder(order.id);

    await userEvent.click(await screen.findByRole('button', { name: 'Cancel order' }));

    expect(await screen.findByText('Cancelled (CustomerRequest)')).toBeInTheDocument();
    // right away, not on the next poll
    expect(await sagaState()).toHaveTextContent('Compensating');
    expect(screen.getByText(/refund-payment sent/)).toBeInTheDocument();
  });

  it('shows the refusal from Order as is (409)', async () => {
    const order = makeOrder({ status: 'Paid' });
    resetOrders([order]);
    setSaga(order.id, 'Paid');
    server.use(
      http.post('*/api/v1/orders/:id/complete', () =>
        HttpResponse.json(
          {
            type: 'about:blank',
            title: 'Conflict',
            status: 409,
            code: 'order.status.invalid_transition',
            detail: 'Order is Cancelled.',
            traceId: 't',
          },
          { status: 409 },
        ),
      ),
    );
    renderOrder(order.id);

    await userEvent.click(await screen.findByRole('button', { name: 'Complete order' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('Order is Cancelled.');
  });

  it('says when the order does not exist', async () => {
    renderOrder('00000000-0000-0000-0000-000000000000');

    expect(await screen.findByRole('alert')).toHaveTextContent('Order not found.');
  });
});
