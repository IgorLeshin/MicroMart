import { describe, expect, it } from 'vitest';
import type { BasketItem } from './basketTypes';
import {
  findPriceChanges,
  previousPrices,
  recordBasketPrices,
  rememberPrices,
} from './priceMemory';

const item = (productId: string, amount: string, isAvailable = true): BasketItem => ({
  productId,
  quantity: 1,
  productName: productId,
  unitPrice: isAvailable ? { amount, currency: 'EUR' } : undefined,
  isAvailable,
});

describe('findPriceChanges', () => {
  it('reports nothing for a product seen for the first time', () => {
    expect(findPriceChanges(new Map(), [item('a', '10.00')]).size).toBe(0);
  });

  it('reports the previous price of a product whose price moved', () => {
    const seen = rememberPrices(new Map(), [item('a', '10.00'), item('b', '5.00')]);

    const changes = findPriceChanges(seen, [item('a', '12.00'), item('b', '5.00')]);

    expect([...changes]).toEqual([['a', { amount: '10.00', currency: 'EUR' }]]);
  });

  it('ignores an unavailable product - it has no price to compare', () => {
    const seen = rememberPrices(new Map(), [item('a', '10.00')]);

    expect(findPriceChanges(seen, [item('a', '', false)]).size).toBe(0);
  });
});

describe('rememberPrices', () => {
  it('keeps the last price seen and does not mutate the input', () => {
    const first = rememberPrices(new Map(), [item('a', '10.00')]);
    const second = rememberPrices(first, [item('a', '12.00')]);

    expect(first.get('a')?.amount).toBe('10.00');
    expect(second.get('a')?.amount).toBe('12.00');
  });
});

describe('recordBasketPrices', () => {
  it('keeps the marker on a later read with the same new price', () => {
    recordBasketPrices([item('a', '10.00')]);
    recordBasketPrices([item('a', '12.00')]);
    recordBasketPrices([item('a', '12.00')]);

    expect(previousPrices().get('a')?.amount).toBe('10.00');
  });

  it('forgets a product that left the basket - re-adding it at a new price is no change', () => {
    recordBasketPrices([item('a', '10.00')]);
    recordBasketPrices([]);
    recordBasketPrices([item('a', '12.00')]);

    expect(previousPrices().size).toBe(0);
  });
});
