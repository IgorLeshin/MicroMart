using FluentValidation.TestHelper;

namespace Basket.Application.Tests;

public class AddBasketItemCommandValidatorTests
{
    private readonly AddBasketItemCommandValidator _validator = new();

    [Fact]
    public void Validate_WithValidCommand_HasNoErrors()
    {
        var result = _validator.TestValidate(new AddBasketItemCommand(Guid.CreateVersion7(), 1));

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void Validate_WithEmptyProductId_HasErrorForProductId()
    {
        var result = _validator.TestValidate(new AddBasketItemCommand(Guid.Empty, 1));

        result.ShouldHaveValidationErrorFor(c => c.ProductId);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(101)]
    public void Validate_WithQuantityOutOfRange_HasErrorForQuantity(int quantity)
    {
        var result = _validator.TestValidate(new AddBasketItemCommand(Guid.CreateVersion7(), quantity));

        result.ShouldHaveValidationErrorFor(c => c.Quantity);
    }
}
