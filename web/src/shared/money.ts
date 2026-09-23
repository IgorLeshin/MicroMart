import type { components } from './api/catalog';

type Money = components['schemas']['Money'];

export function formatMoney(money: Money): string {
  return new Intl.NumberFormat(undefined, {
    style: 'currency',
    currency: money.currency,
  }).format(Number(money.amount));
}
