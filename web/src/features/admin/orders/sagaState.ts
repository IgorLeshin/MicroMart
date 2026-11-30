import { ApiError } from '../../../shared/api/client';
import type { components } from '../../../shared/api/order';
import { isInFlight } from '../../orders/orderStatus';
import type { OrderStatus } from '../../orders/orderTypes';

export type SagaState = components['schemas']['SagaState'];
export type OrderSaga = components['schemas']['OrderSaga'];

// docs/07-order-saga.md: nothing moves a saga in these states any more, so
// the admin page stops asking (docs/08, "Asynchronous statuses"). Paid is not
// final - it waits for completion or a cancellation with refund.
const FINAL: readonly SagaState[] = ['Completed', 'Rejected', 'Compensated'];

export function isSagaFinal(state: SagaState): boolean {
  return FINAL.includes(state);
}

interface FollowInput {
  // undefined - not read yet (or never succeeded); null - no saga (404)
  saga: OrderSaga | null | undefined;
  sagaError?: unknown;
  orderStatus?: OrderStatus;
}

// One rule for every read on the admin order page (docs/08, "Asynchronous
// statuses"): ask until the saga is final. A 4xx (session gone, forbidden)
// will not heal by asking again; a 5xx or a saga not read yet may. An order
// without a saga (closed before orchestration) is followed by its status.
export function shouldFollowSaga({ saga, sagaError, orderStatus }: FollowInput): boolean {
  if (sagaError instanceof ApiError && sagaError.problem.status < 500) return false;
  if (saga === null) return orderStatus !== undefined && isInFlight(orderStatus);
  if (saga === undefined) return true;
  return !isSagaFinal(saga.state);
}
