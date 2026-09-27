namespace Order.Infrastructure;

// ADR-0014: Order calls Catalog's batchGetProducts with its own Client
// Credentials identity, not the caller's JWT - pricing/naming isn't
// user-specific, even during one user's checkout (ADR-0013).
public sealed record CatalogClientOptions(string BaseUrl, string TokenEndpoint, string ClientId, string ClientSecret);
