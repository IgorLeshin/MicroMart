import { useState } from 'react';
import { ApiError } from '../../shared/api/client';
import { CategoryFilter } from './CategoryFilter';
import { ProductCard } from './ProductCard';
import { useProducts } from './useProducts';

const PAGE_SIZE = 12;

export function CatalogPage() {
  const [page, setPage] = useState(1);
  const [categoryId, setCategoryId] = useState<string | undefined>(undefined);

  const { data, isPending, isError, error } = useProducts({ page, pageSize: PAGE_SIZE, categoryId });

  const handleCategoryChange = (nextCategoryId: string | undefined) => {
    setCategoryId(nextCategoryId);
    setPage(1);
  };

  const totalPages = data ? Math.max(1, Math.ceil(data.total / data.pageSize)) : 1;

  return (
    <main className="mx-auto max-w-5xl px-4 py-8">
      <h1 className="mb-6 text-2xl font-semibold text-slate-900">Catalog</h1>

      <div className="mb-6">
        <CategoryFilter value={categoryId} onChange={handleCategoryChange} />
      </div>

      {/* Mutually exclusive branches, in this priority order: an error from
          a page/filter change can arrive while `data` still holds the
          previous page's items (`placeholderData` keeps them visible
          during the transition) - without this ordering, the error
          banner and a stale, now-wrong product grid could render at the
          same time. */}
      {isError ? (
        <p role="alert" className="text-red-600">
          {error instanceof ApiError ? error.message : 'Failed to load products.'}
        </p>
      ) : isPending ? (
        <p role="status">Loading products…</p>
      ) : data.items.length === 0 ? (
        <p>No products found.</p>
      ) : (
        <>
          <div className="grid grid-cols-2 gap-4 sm:grid-cols-3 md:grid-cols-4">
            {data.items.map((product) => (
              <ProductCard key={product.id} product={product} />
            ))}
          </div>

          <div className="mt-6 flex items-center justify-center gap-4">
            <button
              type="button"
              onClick={() => setPage((current) => current - 1)}
              disabled={page <= 1}
              className="rounded border border-slate-300 px-3 py-1 disabled:opacity-40"
            >
              Previous
            </button>
            <span aria-live="polite">
              Page {page} of {totalPages}
            </span>
            <button
              type="button"
              onClick={() => setPage((current) => current + 1)}
              disabled={page >= totalPages}
              className="rounded border border-slate-300 px-3 py-1 disabled:opacity-40"
            >
              Next
            </button>
          </div>
        </>
      )}
    </main>
  );
}
