namespace Catalog.Application.Products;

// Matches docs/api/catalog.openapi.yaml's BatchGetProductsInput (minItems: 1, maxItems: 100).
public static class BatchLimits
{
    public const int MaxProductIds = 100;
}
