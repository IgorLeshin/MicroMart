import { act, screen, waitFor } from '@testing-library/react';
import { HttpResponse, http } from 'msw';
import { describe, expect, it } from 'vitest';
import { disableFakeProviderSwitch, fakeProviderReads } from '../../test/mocks/adminToolHandlers';
import { authFixtures } from '../../test/mocks/handlers';
import { server } from '../../test/mocks/server';
import { renderWithProviders } from '../../test/renderWithProviders';
import { AdminNavLink } from './AdminNavLink';

// Lets pending reads land and render before asserting that something did
// not happen - an absence checked too early proves nothing.
const settle = () => act(() => new Promise((resolve) => setTimeout(resolve, 50)));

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

    await settle();
    expect(screen.queryByRole('link')).not.toBeInTheDocument();
    expect(fakeProviderReads()).toBe(0);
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

  it('renders a link to Dev tools when Payment allows the fake provider switch', async () => {
    server.use(http.get('*/bff/user', () => HttpResponse.json(authFixtures.admin)));

    renderWithProviders(<AdminNavLink />);

    const link = await screen.findByRole('link', { name: 'Dev tools' });
    expect(link).toHaveAttribute('href', '/admin/dev-tools');
  });

  it('hides Dev tools where the switch is off', async () => {
    server.use(http.get('*/bff/user', () => HttpResponse.json(authFixtures.admin)));
    disableFakeProviderSwitch();

    renderWithProviders(<AdminNavLink />);

    await screen.findByRole('link', { name: 'All orders' });
    // the switch answers after the user does
    await waitFor(() => expect(fakeProviderReads()).toBe(1));
    await settle();
    expect(screen.queryByRole('link', { name: 'Dev tools' })).not.toBeInTheDocument();
  });
});
