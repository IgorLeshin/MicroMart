import { useState } from 'react';
import { Link } from 'react-router-dom';
import { ApiError } from '../../shared/api/client';
import { formatMoney } from '../../shared/money';
import { Pagination } from '../../shared/Pagination';
import { useProducts } from '../catalog/useProducts';
import { StockCell, type StockLevel } from './StockCell';
import { useHideProduct } from './useProductMutations';
import { useStockList } from './useStock';

const PAGE_SIZE = 20;

export function AdminProductsPage() {
  const [page, setPage] = useState(1);
  const { data, isPending, isError, error } = useProducts({ page, pageSize: PAGE_SIZE });
  const hideProduct = useHideProduct();
  const stock = useStockList(data?.items.map((p) => p.id) ?? []);
  const levelOf = (productId: string): StockLevel => ({
    stock: stock.data && (stock.data.find((s) => s.productId === productId) ?? null),
    failed: stock.isError,
  });

  const totalPages = data ? Math.max(1, Math.ceil(data.total / data.pageSize)) : 1;

  // Hiding the last item on the current page shrinks totalPages out from
  // under the current page (unlike CatalogPage, which is read-only and
  // never shrinks the list it's paginating) - without this, the page would
  // get stuck showing "No products found." instead of snapping back. This
  // adjusts state during render (React's recommended pattern for "derived
  // state that depends on data from a prior render") rather than an
  // effect - the condition becomes false after the update, so it settles
  // in one extra render pass instead of looping.
  if (data && page > totalPages) {
    setPage(totalPages);
  }

  return (
    <main className="mx-auto max-w-5xl px-4 py-8">
      <div className="mb-6 flex items-center justify-between">
        <h1 className="text-2xl font-semibold text-slate-900">Manage products</h1>
        <Link
          to="/admin/products/new"
          className="rounded bg-blue-600 px-4 py-2 font-medium text-white"
        >
          New product
        </Link>
      </div>

      {hideProduct.isError ? (
        <p role="alert" className="mb-4 text-red-600">
          {hideProduct.error instanceof ApiError
            ? hideProduct.error.message
            : 'Failed to hide product.'}
        </p>
      ) : null}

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
          <table className="w-full text-left text-sm">
            <thead>
              <tr className="border-b border-slate-200 text-slate-500">
                <th className="py-2">Name</th>
                <th className="py-2">Price</th>
                <th className="py-2">Stock</th>
                <th className="py-2">Actions</th>
              </tr>
            </thead>
            <tbody>
              {data.items.map((product) => (
                <tr key={product.id} className="border-b border-slate-100">
                  <td className="py-2">{product.name}</td>
                  <td className="py-2">{formatMoney(product.price)}</td>
                  <td className="py-2">
                    <StockCell
                      productId={product.id}
                      productName={product.name}
                      level={levelOf(product.id)}
                    />
                  </td>
                  <td className="py-2">
                    <div className="flex gap-3">
                      <Link
                        to={`/admin/products/${product.id}/edit`}
                        className="text-blue-600 underline"
                      >
                        Edit
                      </Link>
                      <button
                        type="button"
                        onClick={() => hideProduct.mutate(product.id)}
                        disabled={hideProduct.isPending && hideProduct.variables === product.id}
                        className="text-red-600 underline disabled:opacity-40"
                      >
                        Hide
                      </button>
                    </div>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>

          <Pagination page={page} totalPages={totalPages} onPageChange={setPage} />
        </>
      )}
    </main>
  );
}
