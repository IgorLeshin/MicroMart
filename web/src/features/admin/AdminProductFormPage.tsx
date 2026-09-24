import { useNavigate, useParams } from 'react-router-dom';
import { ApiError } from '../../shared/api/client';
import { useProduct } from '../product/useProduct';
import { ProductForm, type ProductFormValues } from './ProductForm';
import { useCreateProduct, useUpdateProduct } from './useProductMutations';

export function AdminProductFormPage() {
  const { id } = useParams();
  const navigate = useNavigate();
  const isEdit = id !== undefined;

  const productQuery = useProduct(id);
  const createProduct = useCreateProduct();
  const updateProduct = useUpdateProduct(id ?? '');
  const mutation = isEdit ? updateProduct : createProduct;

  if (isEdit && productQuery.isPending) {
    return <p role="status">Loading product…</p>;
  }

  if (isEdit && productQuery.isError) {
    return (
      <main className="mx-auto max-w-3xl px-4 py-8">
        <p role="alert" className="text-red-600">
          Failed to load product.
        </p>
      </main>
    );
  }

  const initialValues: ProductFormValues | undefined =
    isEdit && productQuery.data
      ? {
          name: productQuery.data.name,
          description: productQuery.data.description,
          amount: productQuery.data.price.amount,
          currency: productQuery.data.price.currency,
          imageUrl: productQuery.data.imageUrl,
          categoryId: productQuery.data.categoryId,
        }
      : undefined;

  function handleSubmit(values: ProductFormValues) {
    mutation.mutate(
      {
        name: values.name,
        description: values.description,
        price: { amount: values.amount, currency: values.currency },
        imageUrl: values.imageUrl,
        categoryId: values.categoryId,
      },
      { onSuccess: () => navigate('/admin/products') },
    );
  }

  return (
    <main className="mx-auto max-w-3xl px-4 py-8">
      <h1 className="mb-6 text-2xl font-semibold text-slate-900">
        {isEdit ? 'Edit product' : 'New product'}
      </h1>
      <ProductForm
        initialValues={initialValues}
        submitLabel={isEdit ? 'Save changes' : 'Create product'}
        isSubmitting={mutation.isPending}
        errorMessage={
          mutation.isError
            ? mutation.error instanceof ApiError
              ? mutation.error.message
              : 'Failed to save product.'
            : undefined
        }
        onSubmit={handleSubmit}
      />
    </main>
  );
}
