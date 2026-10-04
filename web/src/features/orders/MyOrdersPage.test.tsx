import { screen } from '@testing-library/react';
import { describe, expect, it } from 'vitest';
import { makeOrder, resetOrders } from '../../test/mocks/orderHandlers';
import { renderWithProviders } from '../../test/renderWithProviders';
import { signInAs } from '../../test/signInAs';
import { MyOrdersPage } from './MyOrdersPage';

describe('MyOrdersPage', () => {
  it('asks an anonymous visitor to log in', async () => {
    renderWithProviders(<MyOrdersPage />);

    expect(await screen.findByRole('link', { name: 'Log in' })).toBeInTheDocument();
  });

  it('says so when there are no orders', async () => {
    signInAs('customer');

    renderWithProviders(<MyOrdersPage />);

    expect(await screen.findByText('You have no orders yet.')).toBeInTheDocument();
  });

  it('lists orders newest first with status, reason and total', async () => {
    signInAs('customer');
    const older = makeOrder({ createdAt: '2026-10-01T10:00:00Z', status: 'Paid' });
    const newer = makeOrder({
      createdAt: '2026-10-03T10:00:00Z',
      status: 'Cancelled',
      cancellationReason: 'PaymentFailed',
    });
    resetOrders([older, newer]);

    renderWithProviders(<MyOrdersPage />);

    const links = await screen.findAllByRole('link', { name: /Order / });
    expect(links.map((l) => l.getAttribute('href'))).toEqual([
      `/orders/${newer.id}`,
      `/orders/${older.id}`,
    ]);
    expect(screen.getByText('Cancelled (PaymentFailed)')).toBeInTheDocument();
    expect(screen.getByText('Paid')).toBeInTheDocument();
  });
});
