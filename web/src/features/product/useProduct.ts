import { useQuery } from '@tanstack/react-query';
import { ApiError, catalogClient } from '../../shared/api/client';

export function useProduct(id: string | undefined) {
  return useQuery({
    queryKey: ['product', id],
    queryFn: async ({ signal }) => {
      const { data, error } = await catalogClient.GET('/products/{id}', {
        params: { path: { id: id! } },
        signal,
      });
      if (error) throw new ApiError(error);
      return data;
    },
    // react-router's useParams types `id` as possibly undefined even on a
    // matched :id route; `enabled` guards the actual runtime check instead
    // of masking it with a fallback empty string that would otherwise
    // fire a request to /products/ and rely on a 404 to "accidentally"
    // look right.
    enabled: id !== undefined,
  });
}
