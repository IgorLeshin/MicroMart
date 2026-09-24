import { screen } from '@testing-library/react';
import { HttpResponse, http } from 'msw';
import { describe, expect, it } from 'vitest';
import { server } from '../../test/mocks/server';
import { authFixtures } from '../../test/mocks/handlers';
import { renderWithProviders } from '../../test/renderWithProviders';
import { AuthNav } from './AuthNav';

describe('AuthNav', () => {
  it('shows a login link when anonymous', async () => {
    renderWithProviders(<AuthNav />);

    const link = await screen.findByRole('link', { name: 'Log in' });
    expect(link).toHaveAttribute('href', '/bff/login?returnUrl=%2F');
  });

  it('shows the username and a logout link when authenticated', async () => {
    server.use(http.get('*/bff/user', () => HttpResponse.json(authFixtures.customer)));

    renderWithProviders(<AuthNav />);

    expect(await screen.findByText('customer1')).toBeInTheDocument();
    const link = screen.getByRole('link', { name: 'Log out' });
    expect(link).toHaveAttribute('href', '/bff/logout?returnUrl=%2F');
  });

  it('marks admin users', async () => {
    server.use(http.get('*/bff/user', () => HttpResponse.json(authFixtures.admin)));

    renderWithProviders(<AuthNav />);

    expect(await screen.findByText('admin1 (admin)')).toBeInTheDocument();
  });

  it('falls back to the login link when the auth check fails, never a false "logged in"', async () => {
    server.use(http.get('*/bff/user', () => HttpResponse.error()));

    renderWithProviders(<AuthNav />);

    expect(await screen.findByRole('link', { name: 'Log in' })).toBeInTheDocument();
  });
});
