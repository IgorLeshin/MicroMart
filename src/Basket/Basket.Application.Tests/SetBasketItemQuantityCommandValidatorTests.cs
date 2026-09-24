using FluentValidation.TestHelper;

namespace Basket.Application.Tests;

public class SetBasketItemQuantityCommandValidatorTests
{
    private readonly SetBasketItemQuantityCommandValidator _validator = new();

    [Fact]
    public void Validate_WithValidCommand_HasNoErrors()
    {
        var result = _validator.TestValidate(new SetBasketItemQuantityCommand(1));

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(101)]
    public void Validate_WithQuantityOutOfRange_HasErrorForQuantity(int quantity)
    {
        var result = _validator.TestValidate(new SetBasketItemQuantityCommand(quantity));

        result.ShouldHaveValidationErrorFor(c => c.Quantity);
    }
}
