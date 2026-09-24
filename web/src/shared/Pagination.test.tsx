import { screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import { renderWithProviders } from '../test/renderWithProviders';
import { Pagination } from './Pagination';

describe('Pagination', () => {
  it('shows the current page and total', () => {
    renderWithProviders(<Pagination page={2} totalPages={5} onPageChange={() => {}} />);

    expect(screen.getByText('Page 2 of 5')).toBeInTheDocument();
  });

  it('disables Previous on the first page and Next on the last page', () => {
    renderWithProviders(<Pagination page={1} totalPages={1} onPageChange={() => {}} />);

    expect(screen.getByRole('button', { name: 'Previous' })).toBeDisabled();
    expect(screen.getByRole('button', { name: 'Next' })).toBeDisabled();
  });

  it('calls onPageChange with the adjacent page', async () => {
    const onPageChange = vi.fn();
    renderWithProviders(<Pagination page={2} totalPages={3} onPageChange={onPageChange} />);

    const user = userEvent.setup();
    await user.click(screen.getByRole('button', { name: 'Next' }));
    expect(onPageChange).toHaveBeenCalledWith(3);

    await user.click(screen.getByRole('button', { name: 'Previous' }));
    expect(onPageChange).toHaveBeenCalledWith(1);
  });
});
