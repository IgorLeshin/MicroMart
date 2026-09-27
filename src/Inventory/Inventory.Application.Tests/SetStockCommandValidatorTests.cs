namespace Inventory.Application.Tests;

public class SetStockCommandValidatorTests
{
    private readonly SetStockCommandValidator _validator = new();

    [Fact]
    public async Task Validate_WithNonNegativeQuantity_IsValid()
    {
        var result = await _validator.ValidateAsync(new SetStockCommand(0));

        result.IsValid.ShouldBeTrue();
    }

    [Fact]
    public async Task Validate_WithNegativeQuantity_IsInvalid()
    {
        var result = await _validator.ValidateAsync(new SetStockCommand(-1));

        result.IsValid.ShouldBeFalse();
    }
}
