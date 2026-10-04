import { describe, expect, it } from 'vitest';
import { sumMoney } from './money';

describe('sumMoney', () => {
  it('adds quantity x price in cents, without floating-point drift', () => {
    expect(
      sumMoney([
        { price: { amount: '0.10', currency: 'EUR' }, quantity: 3 },
        { price: { amount: '0.20', currency: 'EUR' }, quantity: 1 },
      ]),
    ).toEqual({ amount: '0.50', currency: 'EUR' });
  });

  it('is null for no lines', () => {
    expect(sumMoney([])).toBeNull();
  });

  it('is null for mixed currencies rather than a meaningless number', () => {
    expect(
      sumMoney([
        { price: { amount: '1.00', currency: 'EUR' }, quantity: 1 },
        { price: { amount: '1.00', currency: 'USD' }, quantity: 1 },
      ]),
    ).toBeNull();
  });
});
