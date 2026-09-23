import { useQuery } from '@tanstack/react-query';
import { ApiError, catalogClient } from '../../shared/api/client';

export function useCategories() {
  return useQuery({
    queryKey: ['categories'],
    queryFn: async ({ signal }) => {
      const { data, error } = await catalogClient.GET('/categories', { signal });
      if (error) throw new ApiError(error);
      return data;
    },
  });
}
