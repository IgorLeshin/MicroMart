using Catalog.Application.Categories;
using Catalog.Application.Products;
using FluentValidation.TestHelper;

namespace Catalog.Application.Tests.Products;

public class CreateProductCommandValidatorTests
{
    private readonly ICategoryRepository _categoryRepository = Substitute.For<ICategoryRepository>();
    private readonly Guid _categoryId = Guid.CreateVersion7();

    private CreateProductCommandValidator Validator => new(_categoryRepository);

    private CreateProductCommand ValidCommand => new("Mug", "A mug.", 9.99m, "EUR", "https://example.test/mug.png", _categoryId);

    public CreateProductCommandValidatorTests() =>
        _categoryRepository.ExistsAsync(_categoryId, Arg.Any<CancellationToken>()).Returns(true);

    [Fact]
    public async Task Validate_WithValidCommand_HasNoErrors()
    {
        var result = await Validator.TestValidateAsync(ValidCommand);

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Validate_WithBlankName_HasErrorForName(string name)
    {
        var result = await Validator.TestValidateAsync(ValidCommand with { Name = name });

        result.ShouldHaveValidationErrorFor(c => c.Name);
    }

    [Fact]
    public async Task Validate_WithNegativePrice_HasErrorForPriceAmount()
    {
        var result = await Validator.TestValidateAsync(ValidCommand with { PriceAmount = -1m });

        result.ShouldHaveValidationErrorFor(c => c.PriceAmount);
    }

    [Theory]
    [InlineData("EU")]
    [InlineData("EURO")]
    [InlineData("12E")]
    public async Task Validate_WithInvalidCurrency_HasErrorForPriceCurrency(string currency)
    {
        var result = await Validator.TestValidateAsync(ValidCommand with { PriceCurrency = currency });

        result.ShouldHaveValidationErrorFor(c => c.PriceCurrency);
    }

    [Theory]
    [InlineData("not-a-url")]
    [InlineData("javascript:alert(1)")]
    [InlineData("data:image/png;base64,AAAA")]
    public async Task Validate_WithNonHttpImageUrl_HasErrorForImageUrl(string imageUrl)
    {
        var result = await Validator.TestValidateAsync(ValidCommand with { ImageUrl = imageUrl });

        result.ShouldHaveValidationErrorFor(c => c.ImageUrl);
    }

    [Fact]
    public async Task Validate_WithNameOverMaxLength_HasErrorForName()
    {
        var result = await Validator.TestValidateAsync(ValidCommand with { Name = new string('a', 201) });

        result.ShouldHaveValidationErrorFor(c => c.Name);
    }

    [Fact]
    public async Task Validate_WithEmptyCategoryId_HasErrorForCategoryId()
    {
        var result = await Validator.TestValidateAsync(ValidCommand with { CategoryId = Guid.Empty });

        result.ShouldHaveValidationErrorFor(c => c.CategoryId);
    }

    [Fact]
    public async Task Validate_WithUnknownCategoryId_HasErrorForCategoryId()
    {
        var unknownCategoryId = Guid.CreateVersion7();
        _categoryRepository.ExistsAsync(unknownCategoryId, Arg.Any<CancellationToken>()).Returns(false);

        var result = await Validator.TestValidateAsync(ValidCommand with { CategoryId = unknownCategoryId });

        result.ShouldHaveValidationErrorFor(c => c.CategoryId);
    }
}
