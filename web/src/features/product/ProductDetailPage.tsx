import { Link, useParams } from 'react-router-dom';
import { ApiError } from '../../shared/api/client';
import { formatMoney } from '../../shared/money';
import { AddToBasket } from '../basket/AddToBasket';
import { useProduct } from './useProduct';

export function ProductDetailPage() {
  const { id } = useParams();
  const { data: product, isPending, isError, error } = useProduct(id);

  if (id === undefined) {
    return (
      <main className="mx-auto max-w-3xl px-4 py-8">
        <p role="alert" className="text-red-600">
          Invalid product URL.
        </p>
        <Link to="/" className="text-blue-600 underline">
          Back to catalog
        </Link>
      </main>
    );
  }

  if (isPending) {
    return <p role="status">Loading product…</p>;
  }

  if (isError) {
    const notFound = error instanceof ApiError && error.problem.status === 404;
    return (
      <main className="mx-auto max-w-3xl px-4 py-8">
        <p role="alert" className="text-red-600">
          {notFound ? 'Product not found.' : 'Failed to load product.'}
        </p>
        <Link to="/" className="text-blue-600 underline">
          Back to catalog
        </Link>
      </main>
    );
  }

  return (
    <main className="mx-auto max-w-3xl px-4 py-8">
      <Link to="/" className="text-blue-600 underline">
        Back to catalog
      </Link>
      <div className="mt-4 flex flex-col gap-4 sm:flex-row">
        <img
          src={product.imageUrl}
          alt={product.name}
          className="h-64 w-64 rounded-lg object-cover"
        />
        <div>
          <h1 className="text-2xl font-semibold text-slate-900">{product.name}</h1>
          <p className="mt-2 text-lg font-semibold text-slate-700">{formatMoney(product.price)}</p>
          <p className="mt-4 text-slate-600">{product.description}</p>
          <div className="mt-6">
            <AddToBasket productId={product.id} />
          </div>
        </div>
      </div>
    </main>
  );
}
