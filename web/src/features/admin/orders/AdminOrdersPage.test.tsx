import { screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import { listOrderQueries, makeOrder, resetOrders } from '../../../test/mocks/orderHandlers';
import { renderWithProviders } from '../../../test/renderWithProviders';
import { signInAs } from '../../../test/signInAs';
import { AdminOrdersPage } from './AdminOrdersPage';

const OTHER_USER = 'bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb';

const orderLink = (id: string) => ({ name: `Order ${id.slice(0, 8)}` });

function renderPage() {
  signInAs('admin');
  return renderWithProviders(<AdminOrdersPage />, { route: '/admin/orders' });
}

describe('AdminOrdersPage', () => {
  it("lists every user's orders, asking Order for scope=all", async () => {
    const mine = makeOrder({ status: 'Paid' });
    const theirs = makeOrder({ userId: OTHER_USER, status: 'Created' });
    resetOrders([mine, theirs]);

    renderPage();

    const link = await screen.findByRole('link', orderLink(theirs.id));
    expect(link).toHaveAttribute('href', `/admin/orders/${theirs.id}`);
    expect(screen.getByRole('link', orderLink(mine.id))).toBeInTheDocument();
    expect(screen.getByText(`User ${OTHER_USER.slice(0, 8)}`)).toBeInTheDocument();
    expect(listOrderQueries().at(-1)?.get('scope')).toBe('all');
  });

  it('narrows the list to one status', async () => {
    const paid = makeOrder({ status: 'Paid' });
    const created = makeOrder({ status: 'Created' });
    resetOrders([paid, created]);
    renderPage();
    await screen.findByRole('link', orderLink(created.id));

    await userEvent.selectOptions(screen.getByLabelText('Status'), 'Paid');

    await waitFor(() =>
      expect(screen.queryByRole('link', orderLink(created.id))).not.toBeInTheDocument(),
    );
    expect(screen.getByRole('link', orderLink(paid.id))).toBeInTheDocument();
    expect(listOrderQueries().at(-1)?.get('status')).toBe('Paid');
  });

  it('goes back to the first page when the filter changes', async () => {
    resetOrders(
      Array.from({ length: 25 }, (_, i) =>
        makeOrder({
          status: 'Paid',
          createdAt: `2026-10-04T12:00:${String(i).padStart(2, '0')}Z`,
        }),
      ),
    );
    renderPage();
    await userEvent.click(await screen.findByRole('button', { name: 'Next' }));
    expect(await screen.findByText('Page 2 of 2')).toBeInTheDocument();

    await userEvent.selectOptions(screen.getByLabelText('Status'), 'Paid');

    expect(await screen.findByText('Page 1 of 2')).toBeInTheDocument();
    expect(listOrderQueries().at(-1)?.get('page')).toBe('1');
  });

  it('says when no order matches', async () => {
    resetOrders([makeOrder({ status: 'Created' })]);
    renderPage();
    await screen.findByRole('link', { name: /^Order / });

    await userEvent.selectOptions(screen.getByLabelText('Status'), 'Completed');

    expect(await screen.findByText('No orders.')).toBeInTheDocument();
  });
});
