import { screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { HttpResponse, delay, http } from 'msw';
import { describe, expect, it } from 'vitest';
import { setStockLevel, stockListReadLog, stockWriteLog } from '../../test/mocks/adminToolHandlers';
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

// Holds the next stock read until released, then answers with the level as
// it was when the read started - a stale read racing a save.
function holdNextStockRead(staleLevel: number): () => void {
  let release = () => {};
  const released = new Promise<void>((resolve) => {
    release = resolve;
  });
  let held = false;
  server.use(
    http.get('*/api/v1/stock', async () => {
      if (held) return undefined; // later reads: the regular handler
      held = true;
      await released;
      return HttpResponse.json({
        items: [
          { productId: cleanCode.id, quantity: staleLevel, updatedAt: '2026-10-04T12:00:00Z' },
        ],
      });
    }),
  );
  return release;
}

async function saveLevel(row: ReturnType<typeof within>, name: string, level: string) {
  await userEvent.type(row.getByLabelText(`New stock for ${name}`), level);
  await userEvent.click(setButton(row));
}

describe('Stock on the admin products page', () => {
  it('shows the level Inventory holds, and "not set" where there is none', async () => {
    setStockLevel(cleanCode.id, 5);

    renderWithProviders(<AdminProductsPage />);

    expect(await (await rowOf(cleanCode.name)).findByText('5 available')).toBeInTheDocument();
    expect(await (await rowOf(keyboard.name)).findByText('not set')).toBeInTheDocument();
  });

  // One request for the page, not one per row: 20 reads per page view used
  // up the Gateway's rate limit (phase 6.1).
  it('reads the whole page in one request', async () => {
    renderWithProviders(<AdminProductsPage />);

    await (await rowOf(keyboard.name)).findByText('not set');

    expect(stockListReadLog()).toHaveLength(1);
    expect([...stockListReadLog()[0]].sort()).toEqual(productFixtures.map((p) => p.id).sort());
  });

  it('shows "failed to load" in each row when the read fails', async () => {
    server.use(
      http.get('*/api/v1/stock', () =>
        HttpResponse.json(
          { type: 'about:blank', title: 'Bad Request', status: 400, code: 'x', traceId: 't' },
          { status: 400 },
        ),
      ),
    );
    renderWithProviders(<AdminProductsPage />);

    expect(await (await rowOf(cleanCode.name)).findByText('failed to load')).toBeInTheDocument();
    expect((await rowOf(keyboard.name)).getByText('failed to load')).toBeInTheDocument();
  });

  it('keeps a saved level when the page is read again', async () => {
    setStockLevel(cleanCode.id, 5);
    const { queryClient } = renderWithProviders(<AdminProductsPage />);
    const row = await rowOf(cleanCode.name);
    await row.findByText('5 available');

    await userEvent.type(row.getByLabelText(`New stock for ${cleanCode.name}`), '7');
    await userEvent.click(setButton(row));
    await row.findByText('7 available');
    await queryClient.refetchQueries({ queryKey: ['stock'] });

    expect(row.getByText('7 available')).toBeInTheDocument();
  });

  // The save cancels the first read; without asking again the page would
  // stay at "loading…" for good.
  it('ends on the saved level when the save lands during the first read', async () => {
    setStockLevel(cleanCode.id, 5);
    const release = holdNextStockRead(5);
    renderWithProviders(<AdminProductsPage />);
    const row = await rowOf(cleanCode.name);
    await row.findByText('loading…');

    await saveLevel(row, cleanCode.name, '7');
    release();

    expect(await row.findByText('7 available')).toBeInTheDocument();
  });

  // A read started before the save would put the old level back.
  it('does not let a read started before the save put the old level back', async () => {
    setStockLevel(cleanCode.id, 5);
    const { queryClient } = renderWithProviders(<AdminProductsPage />);
    const row = await rowOf(cleanCode.name);
    await row.findByText('5 available');
    const release = holdNextStockRead(5);
    void queryClient.refetchQueries({ queryKey: ['stock'] });

    await saveLevel(row, cleanCode.name, '7');
    await row.findByText('7 available');
    release();
    await new Promise((resolve) => setTimeout(resolve, 50));

    expect(row.getByText('7 available')).toBeInTheDocument();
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
