namespace Inventory.Application;

// EventId is the dedupe key (NFR-ARC-04, processed_messages table); OrderId
// is carried through only for logging/traceability, the decrement itself
// only needs EventId + Items.
public sealed record ApplyOrderCreatedCommand(Guid EventId, Guid OrderId, IReadOnlyList<OrderCreatedItem> Items);
