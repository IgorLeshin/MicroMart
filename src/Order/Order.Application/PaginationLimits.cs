namespace Order.Application;

// Matches the bounds already fixed in docs/api/order.openapi.yaml (page >= 1,
// 1 <= pageSize <= 100), same idiom as Catalog.Application.Products.PaginationLimits.
public static class PaginationLimits
{
    public const int MinPageSize = 1;
    public const int MaxPageSize = 100;

    // Not in the contract - a safety cap so (Page - 1) * MaxPageSize can never
    // overflow int before it reaches the repository.
    public const int MaxPage = 1_000_000;
}
