namespace Catalog.Application.Products;

// Single source of truth for the pagination bounds already fixed in
// docs/api/catalog.openapi.yaml (page >= 1, 1 <= pageSize <= 100), so the
// validator and the repository enforce the same numbers, not duplicated ones.
public static class PaginationLimits
{
    public const int MinPageSize = 1;
    public const int MaxPageSize = 100;
}
