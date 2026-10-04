import { describe, expect, it } from 'vitest';
import { ApiError } from '../../../shared/api/client';
import { isSagaFinal, shouldFollowSaga } from './sagaState';

describe('isSagaFinal', () => {
  it.each(['Completed', 'Rejected', 'Compensated'] as const)('%s is final', (state) => {
    expect(isSagaFinal(state)).toBe(true);
  });

  it.each(['Reserving', 'Charging', 'Paid', 'Compensating'] as const)(
    '%s is still moving',
    (state) => {
      expect(isSagaFinal(state)).toBe(false);
    },
  );
});

const saga = (state: Parameters<typeof isSagaFinal>[0]) => ({
  orderId: 'o',
  state,
  releasePending: false,
  refundPending: false,
  createdAt: '2026-10-04T12:00:00Z',
  updatedAt: '2026-10-04T12:00:00Z',
});
const apiError = (status: number) =>
  new ApiError({ type: 'about:blank', title: 'x', status, code: 'x', traceId: 't' });

describe('shouldFollowSaga', () => {
  it('follows a moving saga and stops at a final one', () => {
    expect(shouldFollowSaga({ saga: saga('Charging'), orderStatus: 'Confirmed' })).toBe(true);
    expect(shouldFollowSaga({ saga: saga('Compensated'), orderStatus: 'Cancelled' })).toBe(false);
  });

  it('follows the order when there is no saga (404)', () => {
    expect(shouldFollowSaga({ saga: null, orderStatus: 'Created' })).toBe(true);
    expect(shouldFollowSaga({ saga: null, orderStatus: 'Completed' })).toBe(false);
    expect(shouldFollowSaga({ saga: null, orderStatus: undefined })).toBe(false);
  });

  it('keeps asking while the saga is unknown or failed with 5xx', () => {
    expect(shouldFollowSaga({ saga: undefined, orderStatus: undefined })).toBe(true);
    expect(shouldFollowSaga({ saga: undefined, sagaError: apiError(503) })).toBe(true);
  });

  it('stops on a 4xx, which asking again will not heal - even with an older saga cached', () => {
    expect(shouldFollowSaga({ saga: saga('Charging'), sagaError: apiError(401) })).toBe(false);
    expect(shouldFollowSaga({ saga: undefined, sagaError: apiError(403) })).toBe(false);
  });
});
