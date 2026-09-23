import { Link } from 'react-router-dom';
import type { components } from '../../shared/api/catalog';
import { formatMoney } from '../../shared/money';

type Product = components['schemas']['Product'];

export function ProductCard({ product }: { product: Product }) {
  return (
    <Link
      to={`/products/${product.id}`}
      className="flex flex-col overflow-hidden rounded-lg border border-slate-200 transition hover:shadow-md"
    >
      <img src={product.imageUrl} alt={product.name} className="h-40 w-full object-cover" />
      <div className="flex flex-1 flex-col gap-1 p-3">
        <h2 className="font-medium text-slate-900">{product.name}</h2>
        <p className="mt-auto font-semibold text-slate-700">{formatMoney(product.price)}</p>
      </div>
    </Link>
  );
}
