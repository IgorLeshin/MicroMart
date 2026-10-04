import { focusManager } from '@tanstack/react-query';
import { act, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { HttpResponse, http } from 'msw';
import { describe, expect, it } from 'vitest';
import {
  disableFakeProviderSwitch,
  fakeProviderWriteLog,
  setFakeProviderMode,
} from '../../../test/mocks/adminToolHandlers';
import { server } from '../../../test/mocks/server';
import { renderWithProviders } from '../../../test/renderWithProviders';
import { DevToolsPage } from './DevToolsPage';

describe('DevToolsPage', () => {
  it('shows the fake provider mode in effect', async () => {
    renderWithProviders(<DevToolsPage />);

    expect(await screen.findByRole('radio', { name: 'Succeed' })).toBeChecked();
    expect(screen.getByRole('status')).toHaveTextContent('In effect: Succeed');
    expect(screen.queryByLabelText('Failure rate')).not.toBeInTheDocument();
  });

  it('follows a change made elsewhere when it reads the switch again', async () => {
    renderWithProviders(<DevToolsPage />);
    expect(await screen.findByRole('radio', { name: 'Succeed' })).toBeChecked();

    setFakeProviderMode('Timeout');
    act(() => {
      focusManager.setFocused(false);
      focusManager.setFocused(true);
    });

    await waitFor(() => expect(screen.getByRole('radio', { name: 'Timeout' })).toBeChecked());
    expect(screen.getByRole('status')).toHaveTextContent('In effect: Timeout');
    focusManager.setFocused(undefined);
  });

  it('lets the browser stop a failure rate outside 0..1', async () => {
    renderWithProviders(<DevToolsPage />);

    await userEvent.click(await screen.findByRole('radio', { name: 'Random' }));
    const rate = screen.getByLabelText('Failure rate');
    await userEvent.clear(rate);
    await userEvent.type(rate, '2');
    await userEvent.click(screen.getByRole('button', { name: 'Save' }));

    expect(rate).toBeInvalid();
    expect(fakeProviderWriteLog()).toEqual([]);
  });

  it('shows the refusal from Payment as is', async () => {
    server.use(
      http.put('*/api/v1/fake-provider', () =>
        HttpResponse.json(
          {
            type: 'about:blank',
            title: 'Bad Request',
            status: 400,
            code: 'validation',
            detail: 'Unknown mode.',
            traceId: 't',
          },
          { status: 400 },
        ),
      ),
    );
    renderWithProviders(<DevToolsPage />);

    await userEvent.click(await screen.findByRole('radio', { name: 'Decline' }));
    await userEvent.click(screen.getByRole('button', { name: 'Save' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('Unknown mode.');
    expect(screen.getByRole('status')).toHaveTextContent('In effect: Succeed');
  });

  it('explains when the switch is off in this environment', async () => {
    disableFakeProviderSwitch();

    renderWithProviders(<DevToolsPage />);

    expect(await screen.findByText(/switch is off/)).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Save' })).not.toBeInTheDocument();
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
  });
});
