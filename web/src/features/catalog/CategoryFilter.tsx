import { useCategories } from './useCategories';

interface CategoryFilterProps {
  value: string | undefined;
  onChange: (categoryId: string | undefined) => void;
}

export function CategoryFilter({ value, onChange }: CategoryFilterProps) {
  const { data: categories } = useCategories();

  return (
    <label className="flex items-center gap-2 text-sm text-slate-700">
      Category
      <select
        name="categoryId"
        value={value ?? ''}
        onChange={(event) => onChange(event.target.value || undefined)}
        className="rounded border border-slate-300 px-2 py-1"
      >
        <option value="">All categories</option>
        {categories?.map((category) => (
          <option key={category.id} value={category.id}>
            {category.name}
          </option>
        ))}
      </select>
    </label>
  );
}
