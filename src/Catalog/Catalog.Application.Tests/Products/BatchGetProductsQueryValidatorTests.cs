using Catalog.Application.Products;
using FluentValidation.TestHelper;

namespace Catalog.Application.Tests.Products;

public class BatchGetProductsQueryValidatorTests
{
    private readonly BatchGetProductsQueryValidator _validator = new();

    [Fact]
    public void Validate_WithOneId_HasNoErrors()
    {
        var result = _validator.TestValidate(new BatchGetProductsQuery([Guid.CreateVersion7()]));

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void Validate_WithNoIds_HasErrorForProductIds()
    {
        var result = _validator.TestValidate(new BatchGetProductsQuery([]));

        result.ShouldHaveValidationErrorFor(q => q.ProductIds);
    }

    [Fact]
    public void Validate_WithMoreThanMaxProductIds_HasErrorForProductIds()
    {
        var tooMany = Enumerable.Range(0, BatchLimits.MaxProductIds + 1).Select(_ => Guid.CreateVersion7()).ToList();

        var result = _validator.TestValidate(new BatchGetProductsQuery(tooMany));

        result.ShouldHaveValidationErrorFor(q => q.ProductIds);
    }
}
