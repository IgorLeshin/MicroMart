import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { ApiError, inventoryClient, retryUnlessClientError } from '../../shared/api/client';
import type { components } from '../../shared/api/inventory';
import { nullOn404 } from '../../shared/api/nullOn404';

type Stock = components['schemas']['Stock'];

const stockQueryKey = (productId: string) => ['stock', productId] as const;

// null - no level set yet: Inventory has no implicit zero (FR-INV-01).
// One read per row of the products page (there is no batch read in the
// contract), so they are not repeated on every window focus.
export function useStock(productId: string) {
  return useQuery({
    retry: retryUnlessClientError,
    staleTime: 10_000,
    refetchOnWindowFocus: false,
    queryKey: stockQueryKey(productId),
    queryFn: async ({ signal }) =>
      nullOn404(
        await inventoryClient.GET('/stock/{productId}', {
          params: { path: { productId } },
          signal,
        }),
      ),
  });
}

// Absolute level, not a delta; reservations already held are untouched.
export function useSetStock(productId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (quantity: number): Promise<Stock> => {
      const { data, error, response } = await inventoryClient.PUT('/stock/{productId}', {
        params: { path: { productId } },
        body: { quantity },
      });
      if (error) throw new ApiError(error, response.status);
      return data;
    },
    onSuccess: async (stock) => {
      // a read started before the write would put the old level back
      await queryClient.cancelQueries({ queryKey: stockQueryKey(productId) });
      queryClient.setQueryData(stockQueryKey(productId), stock);
    },
  });
}
