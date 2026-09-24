import { useState } from 'react';
import { useCategories } from '../catalog/useCategories';

export interface ProductFormValues {
  name: string;
  description: string;
  amount: string;
  currency: string;
  imageUrl: string;
  categoryId: string;
}

interface ProductFormProps {
  initialValues?: ProductFormValues;
  submitLabel: string;
  isSubmitting: boolean;
  errorMessage?: string;
  onSubmit: (values: ProductFormValues) => void;
}

const EMPTY_VALUES: ProductFormValues = {
  name: '',
  description: '',
  amount: '',
  currency: 'EUR',
  imageUrl: '',
  categoryId: '',
};

export function ProductForm({
  initialValues,
  submitLabel,
  isSubmitting,
  errorMessage,
  onSubmit,
}: ProductFormProps) {
  const [values, setValues] = useState<ProductFormValues>(initialValues ?? EMPTY_VALUES);
  const { data: categories } = useCategories();

  function handleChange<K extends keyof ProductFormValues>(field: K, value: ProductFormValues[K]) {
    setValues((current) => ({ ...current, [field]: value }));
  }

  return (
    <form
      onSubmit={(event) => {
        event.preventDefault();
        onSubmit(values);
      }}
      className="flex flex-col gap-4"
    >
      {errorMessage ? (
        <p role="alert" className="text-red-600">
          {errorMessage}
        </p>
      ) : null}

      <label className="flex flex-col gap-1 text-sm text-slate-700">
        Name
        <input
          value={values.name}
          onChange={(event) => handleChange('name', event.target.value)}
          required
          className="rounded border border-slate-300 px-2 py-1"
        />
      </label>

      <label className="flex flex-col gap-1 text-sm text-slate-700">
        Description
        <textarea
          value={values.description}
          onChange={(event) => handleChange('description', event.target.value)}
          required
          className="rounded border border-slate-300 px-2 py-1"
        />
      </label>

      <div className="flex gap-4">
        <label className="flex flex-1 flex-col gap-1 text-sm text-slate-700">
          Price
          <input
            value={values.amount}
            onChange={(event) => handleChange('amount', event.target.value)}
            required
            inputMode="decimal"
            className="rounded border border-slate-300 px-2 py-1"
          />
        </label>
        <label className="flex w-24 flex-col gap-1 text-sm text-slate-700">
          Currency
          <input
            value={values.currency}
            onChange={(event) => handleChange('currency', event.target.value)}
            required
            className="rounded border border-slate-300 px-2 py-1"
          />
        </label>
      </div>

      <label className="flex flex-col gap-1 text-sm text-slate-700">
        Image URL
        <input
          value={values.imageUrl}
          onChange={(event) => handleChange('imageUrl', event.target.value)}
          required
          type="url"
          className="rounded border border-slate-300 px-2 py-1"
        />
      </label>

      <label className="flex flex-col gap-1 text-sm text-slate-700">
        Category
        <select
          value={values.categoryId}
          onChange={(event) => handleChange('categoryId', event.target.value)}
          required
          className="rounded border border-slate-300 px-2 py-1"
        >
          <option value="" disabled>
            Select a category
          </option>
          {categories?.map((category) => (
            <option key={category.id} value={category.id}>
              {category.name}
            </option>
          ))}
        </select>
      </label>

      <button
        type="submit"
        disabled={isSubmitting}
        className="self-start rounded bg-blue-600 px-4 py-2 font-medium text-white disabled:opacity-40"
      >
        {isSubmitting ? 'Saving…' : submitLabel}
      </button>
    </form>
  );
}
