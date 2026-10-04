import type { components } from './api/catalog';

type Money = components['schemas']['Money'];

export function formatMoney(money: Money): string {
  return new Intl.NumberFormat(undefined, {
    style: 'currency',
    currency: money.currency,
  }).format(Number(money.amount));
}

export interface MoneyLine {
  price: Money;
  quantity: number;
}

// An estimate for display only - the authoritative total is the one Order
// computes from its own snapshot at checkout (ADR-0013). Summed in cents so
// 0.10 x 3 is 0.30, not 0.30000000000000004; null when there is nothing to
// add up or the currencies differ (no conversion exists in this system).
// Assumes two minor-unit digits, like the contracts' money format
// (06-api-and-event-conventions.md) - true for every currency used here.
export function sumMoney(lines: readonly MoneyLine[]): Money | null {
  if (lines.length === 0) return null;
  const currency = lines[0].price.currency;
  if (lines.some((l) => l.price.currency !== currency)) return null;
  const cents = lines.reduce(
    (total, l) => total + Math.round(Number(l.price.amount) * 100) * l.quantity,
    0,
  );
  return { amount: (cents / 100).toFixed(2), currency };
}
