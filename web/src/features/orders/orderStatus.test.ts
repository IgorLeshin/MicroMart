import { describe, expect, it } from 'vitest';
import { canBeCancelled, isInFlight, statusLabel } from './orderStatus';

describe('order status hints', () => {
  it.each(['Created', 'Confirmed'] as const)('keeps polling a %s order', (status) => {
    expect(isInFlight(status)).toBe(true);
  });

  it.each(['Paid', 'Completed', 'Cancelled'] as const)('stops polling a %s order', (status) => {
    expect(isInFlight(status)).toBe(false);
  });

  it('offers cancel up to Paid only (FR-ORD-06)', () => {
    expect(canBeCancelled('Paid')).toBe(true);
    expect(canBeCancelled('Completed')).toBe(false);
    expect(canBeCancelled('Cancelled')).toBe(false);
  });

  it('puts the reason next to the status', () => {
    expect(statusLabel({ status: 'Cancelled', cancellationReason: 'OutOfStock' })).toBe(
      'Cancelled (OutOfStock)',
    );
    expect(statusLabel({ status: 'Paid', cancellationReason: null })).toBe('Paid');
  });
});
