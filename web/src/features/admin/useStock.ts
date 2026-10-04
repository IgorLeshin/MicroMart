import { useMutation, useQuery, useQueryClient, type Query } from '@tanstack/react-query';
import { ApiError, inventoryClient, retryUnlessClientError } from '../../shared/api/client';
import type { components } from '../../shared/api/inventory';

export type Stock = components['schemas']['Stock'];

const STOCK_KEY = ['stock'] as const;
const stockListKey = (productIds: readonly string[]) =>
  [...STOCK_KEY, [...productIds].sort()] as const;
// The other half of stockListKey: does this cached page show the product?
const listShows = (query: Query, productId: string) =>
  (query.queryKey as ReturnType<typeof stockListKey>)[1].includes(productId);

// Levels of one page of products in one request (listStock): one read per
// row used up the Gateway's rate limit (phase 6.1). A product missing from
// the answer has no level yet - Inventory has no implicit zero (FR-INV-01).
export function useStockList(productIds: readonly string[]) {
  return useQuery({
    retry: retryUnlessClientError,
    staleTime: 10_000,
    refetchOnWindowFocus: false,
    queryKey: stockListKey(productIds),
    queryFn: async ({ signal }): Promise<readonly Stock[]> => {
      const { data, error, response } = await inventoryClient.GET('/stock', {
        params: { query: { productId: [...productIds] } },
        signal,
      });
      if (error) throw new ApiError(error, response.status);
      return data.items;
    },
    enabled: productIds.length > 0,
  });
}

// Absolute level, not a delta; reservations already held are untouched.
export function useSetStock(productId: string) {
  const queryClient = useQueryClient();
  // only the pages that show this product
  const showsProduct = (query: Query) => listShows(query, productId);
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
      await queryClient.cancelQueries({ queryKey: STOCK_KEY, predicate: showsProduct });
      queryClient.setQueriesData<readonly Stock[]>(
        { queryKey: STOCK_KEY, predicate: showsProduct },
        (levels) => levels && [...levels.filter((s) => s.productId !== productId), stock],
      );
      // a page whose first read was just cancelled has nothing to update
      void queryClient.invalidateQueries({
        queryKey: STOCK_KEY,
        predicate: (query) => showsProduct(query) && query.state.data === undefined,
      });
    },
  });
}
