import { type QueryClient, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { ApiError, basketClient } from '../../shared/api/client';
import type { Basket } from './basketTypes';
import { endCheckoutAttempt } from '../orders/checkoutAttempt';
import { recordBasketPrices } from './priceMemory';

export const basketQueryKey = ['basket'] as const;

// Basket is bound to the session's user (no id in the URL), so it is only
// fetched once the caller is known to be signed in - an anonymous call
// would just be a 401.
export function useBasket(enabled: boolean) {
  return useQuery({
    queryKey: basketQueryKey,
    queryFn: async ({ signal }) => {
      const { data, error } = await basketClient.GET('/basket', { signal });
      if (error) throw new ApiError(error);
      recordBasketPrices(data.items);
      return data;
    },
    enabled,
  });
}

// Every basket mutation answers with the whole updated basket, so the cache
// is replaced with it rather than refetched. A read still in flight is
// cancelled first: landing after the mutation, it would put an older basket
// (and older prices) back over the newer one.
async function applyBasket(queryClient: QueryClient, basket: Basket): Promise<void> {
  await queryClient.cancelQueries({ queryKey: basketQueryKey });
  // The customer changed the basket: a new checkout is a new attempt.
  endCheckoutAttempt();
  recordBasketPrices(basket.items);
  queryClient.setQueryData(basketQueryKey, basket);
}

function useBasketMutation<TVariables>(mutate: (variables: TVariables) => Promise<Basket>) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: mutate,
    onSuccess: (basket) => applyBasket(queryClient, basket),
  });
}

export function useAddBasketItem() {
  return useBasketMutation(async (input: { productId: string; quantity: number }) => {
    const { data, error } = await basketClient.POST('/basket/items', { body: input });
    if (error) throw new ApiError(error);
    return data;
  });
}

export function useSetBasketItemQuantity() {
  return useBasketMutation(
    async ({ productId, quantity }: { productId: string; quantity: number }) => {
      const { data, error } = await basketClient.PUT('/basket/items/{productId}', {
        params: { path: { productId } },
        body: { quantity },
      });
      if (error) throw new ApiError(error);
      return data;
    },
  );
}

export function useRemoveBasketItem() {
  return useBasketMutation(async (productId: string) => {
    const { data, error } = await basketClient.DELETE('/basket/items/{productId}', {
      params: { path: { productId } },
    });
    if (error) throw new ApiError(error);
    return data;
  });
}

export function useClearBasket() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async () => {
      const { error } = await basketClient.DELETE('/basket');
      if (error) throw new ApiError(error);
    },
    onSuccess: async () => {
      await queryClient.cancelQueries({ queryKey: basketQueryKey });
      endCheckoutAttempt();
      recordBasketPrices([]);
      queryClient.setQueryData<Basket>(
        basketQueryKey,
        (basket) => basket && { ...basket, items: [] },
      );
    },
  });
}
