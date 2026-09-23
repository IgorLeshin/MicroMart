using Catalog.Application.Categories;
using Catalog.Application.Products;
using FluentValidation.TestHelper;

namespace Catalog.Application.Tests.Products;

public class EditProductCommandValidatorTests
{
    private readonly ICategoryRepository _categoryRepository = Substitute.For<ICategoryRepository>();
    private readonly Guid _categoryId = Guid.CreateVersion7();

    private EditProductCommandValidator Validator => new(_categoryRepository);

    private EditProductCommand ValidCommand => new("Mug", "A mug.", 9.99m, "EUR", "https://example.test/mug.png", _categoryId);

    public EditProductCommandValidatorTests() =>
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
    public async Task Validate_WithBlankDescription_HasErrorForDescription(string description)
    {
        var result = await Validator.TestValidateAsync(ValidCommand with { Description = description });

        result.ShouldHaveValidationErrorFor(c => c.Description);
    }

    [Theory]
    [InlineData("not-a-url")]
    [InlineData("javascript:alert(1)")]
    public async Task Validate_WithNonHttpImageUrl_HasErrorForImageUrl(string imageUrl)
    {
        var result = await Validator.TestValidateAsync(ValidCommand with { ImageUrl = imageUrl });

        result.ShouldHaveValidationErrorFor(c => c.ImageUrl);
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
