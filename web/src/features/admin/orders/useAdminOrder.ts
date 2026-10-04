import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useCallback, useEffect, useRef } from 'react';
import { ApiError, inventoryClient, orderClient, paymentClient } from '../../../shared/api/client';
import { ORDER_POLL_INTERVAL_MS } from '../../orders/orderStatus';
import type { Order } from '../../orders/orderTypes';
import { orderQueryKey, useOrder } from '../../orders/useOrders';
import { shouldFollowSaga, type OrderSaga } from './sagaState';

// Everything the admin page reads besides the order itself; invalidated as
// one after an admin action.
export const adminOrderKey = (id: string) => ['admin-order', id] as const;
const sagaKey = (id: string) => [...adminOrderKey(id), 'saga'] as const;

// docs/08, "Отсутствие данных — не ошибка": 404 means the saga has not got
// there (or never will), so it is an answer, not a failure.
function nullOn404<T>(result: { data?: T; error?: unknown; response: Response }): T | null {
  if (result.response.status === 404) return null;
  if (result.error !== undefined) throw new ApiError(result.error, result.response.status);
  return result.data ?? null;
}

// Order, saga, reservation and payment of one order (FR-WEB-04), all asked
// again while shouldFollowSaga says so. The rule needs the saga and the order
// at once, so it reads both from the cache when a query schedules its next
// fetch, instead of passing results between hooks.
export function useAdminOrderReads(id: string) {
  const queryClient = useQueryClient();
  const follow = useCallback(() => {
    const saga = queryClient.getQueryState<OrderSaga | null, Error>(sagaKey(id));
    const order = queryClient.getQueryData<Order>(orderQueryKey(id));
    return shouldFollowSaga({
      saga: saga?.data,
      sagaError: saga?.error,
      orderStatus: order?.status,
    });
  }, [queryClient, id]);
  const every = () => (follow() ? ORDER_POLL_INTERVAL_MS : false);

  const order = useOrder(id, { poll: follow });
  const saga = useQuery({
    queryKey: sagaKey(id),
    queryFn: async ({ signal }) =>
      nullOn404(await orderClient.GET('/orders/{id}/saga', { params: { path: { id } }, signal })),
    refetchInterval: every,
  });
  const reservation = useQuery({
    queryKey: [...adminOrderKey(id), 'reservation'],
    queryFn: async ({ signal }) =>
      nullOn404(
        await inventoryClient.GET('/reservations/{orderId}', {
          params: { path: { orderId: id } },
          signal,
        }),
      ),
    refetchInterval: every,
  });
  const payment = useQuery({
    queryKey: [...adminOrderKey(id), 'payment'],
    queryFn: async ({ signal }) =>
      nullOn404(
        await paymentClient.GET('/payments/{orderId}', {
          params: { path: { orderId: id } },
          signal,
        }),
      ),
    refetchInterval: every,
  });

  useFinalRefresh(id, follow());
  return { order, saga, reservation, payment };
}

// The four reads run on their own timers, so when the saga turns final the
// others may hold a value up to one interval older (reservation Reserved next
// to a Compensated saga). One last read of everything when following stops.
function useFinalRefresh(id: string, following: boolean) {
  const queryClient = useQueryClient();
  const wasFollowing = useRef(following);
  useEffect(() => {
    if (wasFollowing.current && !following) {
      void queryClient.invalidateQueries({ queryKey: adminOrderKey(id) });
      void queryClient.invalidateQueries({ queryKey: orderQueryKey(id) });
    }
    wasFollowing.current = following;
  }, [queryClient, id, following]);
}

export function useCompleteOrder(id: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (): Promise<Order> => {
      const { data, error, response } = await orderClient.POST('/orders/{id}/complete', {
        params: { path: { id } },
      });
      if (error) throw new ApiError(error, response.status);
      return data;
    },
    onSuccess: async (order) => {
      // A poll still in flight would put the pre-completion status back.
      await queryClient.cancelQueries({ queryKey: orderQueryKey(id) });
      queryClient.setQueryData(orderQueryKey(id), order);
      void queryClient.invalidateQueries({ queryKey: adminOrderKey(id) });
      void queryClient.invalidateQueries({ queryKey: ['orders'] });
    },
    // 409: the order moved on meanwhile - show what it is now.
    onError: () => queryClient.invalidateQueries({ queryKey: orderQueryKey(id) }),
  });
}
