namespace Basket.Domain;

// Single source of truth for the quantity bounds already fixed in
// docs/api/basket.openapi.yaml (1 <= quantity <= 100), so the domain and the
// Application-layer validator enforce the same numbers, not duplicated ones.
public static class QuantityLimits
{
    public const int Min = 1;
    public const int Max = 100;
}
