namespace Inventory.Application;

// One line item from a consumed order.created event (docs/api/events/schemas/order.created.v1.json)
// - what ApplyOrderCreatedHandler needs to decrement stock (FR-INV-04). The
// consumer (Inventory.Infrastructure) parses the Kafka JSON envelope into
// this before calling the handler; Application does not know the envelope shape.
public sealed record OrderCreatedItem(Guid ProductId, int Quantity);
