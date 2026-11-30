# ADR-0013: Data of other services — references by ID and a snapshot at checkout

- Status: Accepted (2026-09-21)
- Date: 2026-09-21
- Related: NFR-ARC-01, FR-BSK-03/04/05, FR-INV-01, ADR-0006
- Translated to English: 2026-11-29 (ADR-0023)

## Context

Services do not read other services' databases. But Order needs the product name and price, and Inventory needs product identifiers. We need a rule for how data gets into another service.

## Options

1. **A synchronous request to the owner** at the moment the data is needed (Order → Catalog at checkout). Simple, the data is always fresh; depends on Catalog being available.
2. **Event-carried state transfer / a local projection:** Catalog publishes change events, consumers keep a copy of the fields they need. Resilient to the owner going down, but more complex and gives eventual consistency.
3. **A shared database:** rejected (NFR-ARC-01).

## Decision

- Between services we store **only references by ID** (`productId`), not copies of the whole entity.
- At checkout **Order** gets the current name and price from Catalog synchronously (a batch request by a list of IDs, FR-CAT-06) and saves them in the order as a **snapshot**. The snapshot does not change; later catalog changes do not affect the order.
- **Basket** uses the same batch request to re-check prices (FR-BSK-05).
- **Inventory** stores stock by `productId`; the values are set by an administrator through the Inventory API. There is no dependency on Catalog events.
- Projections built from events are used only where they add value: search in Elasticsearch (phase 8).

## Consequences

Checkout depends on Catalog being available: it needs a timeout and a circuit breaker (phase 4), and a clear error on failure. A reference to a non-existent `productId` in Inventory is allowed (there is no cascading check); this is an accepted trade-off.
