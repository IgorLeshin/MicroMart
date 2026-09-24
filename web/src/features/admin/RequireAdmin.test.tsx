import { screen } from '@testing-library/react';
import { HttpResponse, http } from 'msw';
import { describe, expect, it } from 'vitest';
import { authFixtures } from '../../test/mocks/handlers';
import { server } from '../../test/mocks/server';
import { renderWithProviders } from '../../test/renderWithProviders';
import { RequireAdmin } from './RequireAdmin';

describe('RequireAdmin', () => {
  it('renders its children for an admin user', async () => {
    server.use(http.get('*/bff/user', () => HttpResponse.json(authFixtures.admin)));

    renderWithProviders(
      <RequireAdmin>
        <p>Admin content</p>
      </RequireAdmin>,
    );

    expect(await screen.findByText('Admin content')).toBeInTheDocument();
  });

  it('denies a customer', async () => {
    server.use(http.get('*/bff/user', () => HttpResponse.json(authFixtures.customer)));

    renderWithProviders(
      <RequireAdmin>
        <p>Admin content</p>
      </RequireAdmin>,
    );

    expect(await screen.findByRole('alert')).toHaveTextContent('Admin access required.');
    expect(screen.queryByText('Admin content')).not.toBeInTheDocument();
  });

  it('denies an anonymous user', async () => {
    // Default handler (authFixtures.anonymous) applies - no override needed.
    renderWithProviders(
      <RequireAdmin>
        <p>Admin content</p>
      </RequireAdmin>,
    );

    expect(await screen.findByRole('alert')).toHaveTextContent('Admin access required.');
  });
});
