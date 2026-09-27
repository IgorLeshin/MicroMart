namespace Basket.Infrastructure;

// ADR-0014: Basket calls Catalog's batchGetProducts with a Client Credentials
// token (a service identity), not the caller's own JWT - reading the catalog
// isn't a user-specific action, even though it happens inside a per-user
// basket request.
public sealed record CatalogClientOptions(string BaseUrl, string TokenEndpoint, string ClientId, string ClientSecret);
