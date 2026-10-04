import { screen, waitFor } from '@testing-library/react';
import { HttpResponse, http } from 'msw';
import { describe, expect, it } from 'vitest';
import { authFixtures } from '../../test/mocks/handlers';
import { server } from '../../test/mocks/server';
import { renderWithProviders } from '../../test/renderWithProviders';
import { AdminNavLink } from './AdminNavLink';

describe('AdminNavLink', () => {
  it('renders nothing for an anonymous user', async () => {
    renderWithProviders(<AdminNavLink />);

    await waitFor(() => {
      expect(screen.queryByRole('link')).not.toBeInTheDocument();
    });
  });

  it('renders nothing for a customer', async () => {
    server.use(http.get('*/bff/user', () => HttpResponse.json(authFixtures.customer)));

    renderWithProviders(<AdminNavLink />);

    await waitFor(() => {
      expect(screen.queryByRole('link')).not.toBeInTheDocument();
    });
  });

  it('renders a link to the admin section for an admin', async () => {
    server.use(http.get('*/bff/user', () => HttpResponse.json(authFixtures.admin)));

    renderWithProviders(<AdminNavLink />);

    const link = await screen.findByRole('link', { name: 'Admin' });
    expect(link).toHaveAttribute('href', '/admin/products');
  });

  // Not "Admin orders": Playwright matches role names as substrings, and the
  // E2E finds the products link by 'Admin'.
  it('renders a link to all orders for an admin', async () => {
    server.use(http.get('*/bff/user', () => HttpResponse.json(authFixtures.admin)));

    renderWithProviders(<AdminNavLink />);

    const link = await screen.findByRole('link', { name: 'All orders' });
    expect(link).toHaveAttribute('href', '/admin/orders');
  });
});
