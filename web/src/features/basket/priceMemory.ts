import type { BasketItem, Money } from './basketTypes';

export type SeenPrices = ReadonlyMap<string, Money>;

// FR-BSK-05 "price changed": Basket has no server-side flag for it - the
// contract says to compare unitPrice across two reads of the same basket
// (basket.openapi.yaml, BasketItem). Pure functions below; the module state
// after them is the "previous read" for this browser tab.

export function findPriceChanges(seen: SeenPrices, items: readonly BasketItem[]): SeenPrices {
  const changes = new Map<string, Money>();
  for (const item of items) {
    const previous = seen.get(item.productId);
    if (previous && item.unitPrice && previous.amount !== item.unitPrice.amount) {
      changes.set(item.productId, previous);
    }
  }
  return changes;
}

export function rememberPrices(seen: SeenPrices, items: readonly BasketItem[]): SeenPrices {
  const next = new Map(seen);
  for (const item of items) {
    if (item.unitPrice) next.set(item.productId, item.unitPrice);
  }
  return next;
}

// Tab-lifetime memory: login and logout are full-page navigations, so it
// never outlives the user who built it. Written only when a basket response
// arrives (useBasket's query and mutations, before the cache update), read
// during render - so a render always sees the changes that belong to the
// basket it is rendering. A marker stays while the product stays in the
// basket - it tells the customer the price moved, it is not a one-off toast.
let seenPrices: SeenPrices = new Map();
let priceChanges: SeenPrices = new Map();

export function recordBasketPrices(items: readonly BasketItem[]): void {
  const inBasket = new Set(items.map((i) => i.productId));
  const stillRelevant = [...priceChanges].filter(([productId]) => inBasket.has(productId));
  // Pruned too: a product removed and added again later must be compared
  // with nothing, not with the price it had before it left the basket.
  const seenInBasket = new Map([...seenPrices].filter(([productId]) => inBasket.has(productId)));
  priceChanges = new Map([...stillRelevant, ...findPriceChanges(seenInBasket, items)]);
  seenPrices = rememberPrices(seenInBasket, items);
}

// The price the customer last saw, for products whose price has moved since.
export function previousPrices(): SeenPrices {
  return priceChanges;
}

export function resetPriceMemory(): void {
  seenPrices = new Map();
  priceChanges = new Map();
}
