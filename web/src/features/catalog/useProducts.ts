import { useQuery } from '@tanstack/react-query';
import { ApiError, catalogClient } from '../../shared/api/client';

export interface ProductsQuery {
  page: number;
  pageSize: number;
  categoryId?: string;
}

export function useProducts(query: ProductsQuery) {
  return useQuery({
    queryKey: ['products', query],
    queryFn: async ({ signal }) => {
      const { data, error } = await catalogClient.GET('/products', {
        params: { query },
        signal,
      });
      if (error) throw new ApiError(error);
      return data;
    },
    placeholderData: (previous) => previous,
  });
}
