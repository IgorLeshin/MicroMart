import { useId, useState, type FormEvent } from 'react';
import { useSetStock, type Stock } from './useStock';

// What the page's one listStock read says about this product: undefined -
// not read yet, null - no level set (no implicit zero, FR-INV-01).
export type StockLevel = { stock: Stock | null | undefined; failed: boolean };

interface Props {
  productId: string;
  productName: string;
  level: StockLevel;
}

// Stock lives in Inventory, the product in Catalog: the cell shows and
// writes Inventory by productId and computes nothing from the two (FR-WEB-05).
export function StockCell({ productId, productName, level }: Props) {
  const setStock = useSetStock(productId);
  const [draft, setDraft] = useState('');
  const levelId = useId();

  const onSubmit = (event: FormEvent) => {
    event.preventDefault();
    setStock.mutate(Number(draft), { onSuccess: () => setDraft('') });
  };

  return (
    <div>
      {/* polite: the new level is the answer to "Set" */}
      <p id={levelId} className="text-sm" aria-live="polite">
        {describeStock(level)}
      </p>
      <form onSubmit={onSubmit} className="mt-1 flex gap-2">
        <input
          type="number"
          min={0}
          step={1}
          value={draft}
          onChange={(e) => setDraft(e.target.value)}
          // locked while saving: what is typed now would be cleared on success
          disabled={setStock.isPending}
          aria-label={`New stock for ${productName}`}
          aria-describedby={levelId}
          className="w-20 rounded border border-slate-300 px-2 py-0.5 text-sm"
        />
        <button
          type="submit"
          disabled={draft === '' || setStock.isPending}
          aria-label={`Set stock for ${productName}`}
          className="text-sm text-blue-600 underline disabled:opacity-40"
        >
          Set
        </button>
      </form>
      {setStock.isError && (
        <p role="alert" className="mt-1 text-sm text-red-600">
          {setStock.error.message}
        </p>
      )}
    </div>
  );
}

function describeStock({ stock, failed }: StockLevel): string {
  if (stock === null) return 'not set';
  if (stock !== undefined) return `${stock.quantity} available`;
  return failed ? 'failed to load' : 'loading…';
}
