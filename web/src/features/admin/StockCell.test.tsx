import { screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { HttpResponse, delay, http } from 'msw';
import { describe, expect, it } from 'vitest';
import { setStockLevel, stockWriteLog } from '../../test/mocks/adminToolHandlers';
import { productFixtures } from '../../test/mocks/handlers';
import { server } from '../../test/mocks/server';
import { renderWithProviders } from '../../test/renderWithProviders';
import { AdminProductsPage } from './AdminProductsPage';

const [cleanCode, keyboard] = productFixtures;

const setButton = (row: ReturnType<typeof within>) =>
  row.getByRole('button', { name: /^Set stock for / });

async function rowOf(name: string) {
  const row = (await screen.findByText(name)).closest('tr');
  if (!row) throw new Error(`no row for ${name}`);
  return within(row);
}

describe('Stock on the admin products page', () => {
  it('shows the level Inventory holds, and "not set" where there is none', async () => {
    setStockLevel(cleanCode.id, 5);

    renderWithProviders(<AdminProductsPage />);

    expect(await (await rowOf(cleanCode.name)).findByText('5 available')).toBeInTheDocument();
    expect(await (await rowOf(keyboard.name)).findByText('not set')).toBeInTheDocument();
  });

  it('sets an absolute level', async () => {
    setStockLevel(cleanCode.id, 5);
    renderWithProviders(<AdminProductsPage />);
    const row = await rowOf(cleanCode.name);
    await row.findByText('5 available');

    await userEvent.type(row.getByLabelText(`New stock for ${cleanCode.name}`), '12');
    await userEvent.click(setButton(row));

    expect(await row.findByText('12 available')).toBeInTheDocument();
    expect(stockWriteLog()).toEqual([{ productId: cleanCode.id, body: { quantity: 12 } }]);
    expect(row.getByLabelText(`New stock for ${cleanCode.name}`)).toHaveValue(null);
  });

  it('creates the level for a product that has none yet', async () => {
    renderWithProviders(<AdminProductsPage />);
    const row = await rowOf(keyboard.name);
    await row.findByText('not set');

    await userEvent.type(row.getByLabelText(`New stock for ${keyboard.name}`), '0');
    await userEvent.click(setButton(row));

    expect(await row.findByText('0 available')).toBeInTheDocument();
  });

  it('offers Set only once a value is entered', async () => {
    renderWithProviders(<AdminProductsPage />);
    const row = await rowOf(keyboard.name);

    expect(setButton(row)).toBeDisabled();
  });

  it('shows the refusal from Inventory as is', async () => {
    server.use(
      http.put('*/api/v1/stock/:productId', () =>
        HttpResponse.json(
          {
            type: 'about:blank',
            title: 'Bad Request',
            status: 400,
            code: 'validation',
            detail: 'Quantity must be 0 or more.',
            traceId: 't',
          },
          { status: 400 },
        ),
      ),
    );
    renderWithProviders(<AdminProductsPage />);
    const row = await rowOf(keyboard.name);

    await userEvent.type(row.getByLabelText(`New stock for ${keyboard.name}`), '3');
    await userEvent.click(setButton(row));

    expect(await row.findByRole('alert')).toHaveTextContent('Quantity must be 0 or more.');
  });

  it('names each Set button after its product', async () => {
    renderWithProviders(<AdminProductsPage />);

    expect(
      await screen.findByRole('button', { name: `Set stock for ${keyboard.name}` }),
    ).toBeInTheDocument();
  });

  it('lets the browser stop a level that is not a whole number', async () => {
    renderWithProviders(<AdminProductsPage />);
    const row = await rowOf(keyboard.name);
    const input = row.getByLabelText(`New stock for ${keyboard.name}`);

    await userEvent.type(input, '1.5');
    await userEvent.click(setButton(row));

    // step=1: the form is not submitted, the browser shows why
    expect(input).toBeInvalid();
    expect(stockWriteLog()).toEqual([]);
  });

  it('locks the field while the level is being saved', async () => {
    server.use(
      http.put('*/api/v1/stock/:productId', async () => {
        await delay('infinite');
        return HttpResponse.json({});
      }),
    );
    renderWithProviders(<AdminProductsPage />);
    const row = await rowOf(keyboard.name);
    const input = row.getByLabelText(`New stock for ${keyboard.name}`);

    await userEvent.type(input, '4');
    await userEvent.click(setButton(row));

    expect(input).toBeDisabled();
    expect(setButton(row)).toBeDisabled();
  });
});
