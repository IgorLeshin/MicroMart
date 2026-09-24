import { screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import { categoryFixtures } from '../../test/mocks/handlers';
import { renderWithProviders } from '../../test/renderWithProviders';
import { ProductForm } from './ProductForm';

describe('ProductForm', () => {
  it('submits the entered values', async () => {
    const handleSubmit = vi.fn();
    renderWithProviders(
      <ProductForm submitLabel="Create product" isSubmitting={false} onSubmit={handleSubmit} />,
    );

    const user = userEvent.setup();
    await user.type(screen.getByLabelText('Name'), 'New Gadget');
    await user.type(screen.getByLabelText('Description'), 'A shiny new gadget.');
    await user.type(screen.getByLabelText('Price'), '19.99');
    await user.clear(screen.getByLabelText('Currency'));
    await user.type(screen.getByLabelText('Currency'), 'EUR');
    await user.type(screen.getByLabelText('Image URL'), 'https://example.test/gadget.jpg');
    await user.selectOptions(await screen.findByLabelText('Category'), categoryFixtures[0].name);
    await user.click(screen.getByRole('button', { name: 'Create product' }));

    expect(handleSubmit).toHaveBeenCalledWith({
      name: 'New Gadget',
      description: 'A shiny new gadget.',
      amount: '19.99',
      currency: 'EUR',
      imageUrl: 'https://example.test/gadget.jpg',
      categoryId: categoryFixtures[0].id,
    });
  });

  it('prefills fields from initialValues', () => {
    renderWithProviders(
      <ProductForm
        initialValues={{
          name: 'Existing',
          description: 'Existing description',
          amount: '10.00',
          currency: 'EUR',
          imageUrl: 'https://example.test/x.jpg',
          categoryId: categoryFixtures[0].id,
        }}
        submitLabel="Save changes"
        isSubmitting={false}
        onSubmit={() => {}}
      />,
    );

    expect(screen.getByLabelText('Name')).toHaveValue('Existing');
    expect(screen.getByLabelText('Description')).toHaveValue('Existing description');
    expect(screen.getByLabelText('Price')).toHaveValue('10.00');
  });

  it('shows the error message and disables submit while submitting', () => {
    renderWithProviders(
      <ProductForm
        submitLabel="Create product"
        isSubmitting={true}
        errorMessage="Something went wrong."
        onSubmit={() => {}}
      />,
    );

    expect(screen.getByRole('alert')).toHaveTextContent('Something went wrong.');
    expect(screen.getByRole('button', { name: 'Saving…' })).toBeDisabled();
  });
});
