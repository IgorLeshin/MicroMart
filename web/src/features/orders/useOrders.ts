import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { ApiError, orderClient } from '../../shared/api/client';
import { basketQueryKey } from '../basket/useBasket';
import { checkoutKey, endCheckoutAttempt, isDefinitive } from './checkoutAttempt';
import { ORDER_POLL_INTERVAL_MS, isInFlight } from './orderStatus';
import type { Order, OrderStatus } from './orderTypes';

export interface OrderListParams {
  scope: 'mine' | 'all';
  status?: OrderStatus;
  page: number;
}

export const orderQueryKey = (id: string | undefined) => ['order', id] as const;

export function useOrders(params: OrderListParams, enabled = true) {
  return useQuery({
    queryKey: ['orders', params],
    queryFn: async ({ signal }) => {
      const { data, error, response } = await orderClient.GET('/orders', {
        params: { query: { ...params, pageSize: 20 } },
        signal,
      });
      if (error) throw new ApiError(error, response.status);
      return data;
    },
    enabled,
  });
}

// The saga moves the status without the browser (docs/08, "Asynchronous
// statuses"): ask again while the order is still in flight, stop after.
// `poll` replaces that rule for a page that knows better - the admin page
// follows the saga, which keeps moving after the order is Cancelled.
export function useOrder(id: string | undefined, { poll }: { poll?: () => boolean } = {}) {
  return useQuery({
    queryKey: orderQueryKey(id),
    queryFn: async ({ signal }) => {
      const { data, error, response } = await orderClient.GET('/orders/{id}', {
        params: { path: { id: id! } },
        signal,
      });
      if (error) throw new ApiError(error, response.status);
      return data;
    },
    enabled: id !== undefined,
    // Bounded by the domain: the saga deadline (FR-ORD-07) moves every
    // in-flight order on within minutes. A 4xx (session gone, order not
    // found) will not heal by asking again, so polling stops there.
    refetchInterval: (query) => {
      const { data, error } = query.state;
      if (error instanceof ApiError && error.problem.status < 500) return false;
      if (poll) return poll() ? ORDER_POLL_INTERVAL_MS : false;
      return data && isInFlight(data.status) ? ORDER_POLL_INTERVAL_MS : false;
    },
  });
}

// Long enough for a slow Order (Basket and Catalog calls under Polly), short
// enough that a hung request ends as "may have been placed" instead of an
// endless spinner; a timeout keeps the key (checkoutAttempt.ts).
const CHECKOUT_TIMEOUT_MS = 15_000;

export function useCreateOrder() {
  const queryClient = useQueryClient();

  return useMutation({
    mutationFn: async (): Promise<Order> => {
      const { data, error, response } = await orderClient.POST('/orders', {
        params: { header: { 'Idempotency-Key': checkoutKey() } },
        signal: AbortSignal.timeout(CHECKOUT_TIMEOUT_MS),
      });
      if (error) throw new ApiError(error, response.status);
      if (!data) throw new Error('Order answered without the order.');
      return data;
    },
    retry: (failureCount, error) => !isDefinitive(error) && failureCount < 2,
    retryDelay: 500,
    onSuccess: (order) => {
      endCheckoutAttempt();
      queryClient.setQueryData(orderQueryKey(order.id), order);
      // Order cleared the basket at checkout (FR-BSK-04).
      void queryClient.invalidateQueries({ queryKey: basketQueryKey });
      void queryClient.invalidateQueries({ queryKey: ['orders'] });
    },
    onError: (error) => {
      if (isDefinitive(error)) endCheckoutAttempt();
      // Not definitive: the order may exist, and the basket may be empty now.
      else void queryClient.invalidateQueries({ queryKey: basketQueryKey });
    },
  });
}

export function useCancelOrder(id: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (): Promise<Order> => {
      const { data, error, response } = await orderClient.POST('/orders/{id}/cancel', {
        params: { path: { id } },
      });
      if (error) throw new ApiError(error, response.status);
      return data;
    },
    onSuccess: async (order) => {
      // A poll still in flight would put the pre-cancel status back.
      await queryClient.cancelQueries({ queryKey: orderQueryKey(id) });
      queryClient.setQueryData(orderQueryKey(id), order);
      void queryClient.invalidateQueries({ queryKey: ['orders'] });
    },
    // 409: the order moved on meanwhile - show what it is now.
    onError: () => queryClient.invalidateQueries({ queryKey: orderQueryKey(id) }),
  });
}
