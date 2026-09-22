namespace Catalog.Application.Products;

// Single source of truth for the pagination bounds already fixed in
// docs/api/catalog.openapi.yaml (page >= 1, 1 <= pageSize <= 100), so the
// validator and the repository enforce the same numbers, not duplicated ones.
public static class PaginationLimits
{
    public const int MinPageSize = 1;
    public const int MaxPageSize = 100;

    // Not in the contract - a safety cap so (Page - 1) * MaxPageSize can never
    // overflow int, so a well-formed request can never reach the repository's
    // own overflow guard and turn into a 500 instead of a clean 400.
    public const int MaxPage = 1_000_000;
}
