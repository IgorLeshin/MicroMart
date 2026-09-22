using Catalog.Application.Products;
using FluentValidation.TestHelper;

namespace Catalog.Application.Tests.Products;

public class ListProductsQueryValidatorTests
{
    private readonly ListProductsQueryValidator _validator = new();

    [Fact]
    public void Validate_WithDefaults_HasNoErrors()
    {
        var result = _validator.TestValidate(new ListProductsQuery());

        result.ShouldNotHaveAnyValidationErrors();
    }

    [Fact]
    public void Validate_WithPageBelowOne_HasErrorForPage()
    {
        var result = _validator.TestValidate(new ListProductsQuery(Page: 0));

        result.ShouldHaveValidationErrorFor(q => q.Page);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    public void Validate_WithPageSizeOutOfRange_HasErrorForPageSize(int pageSize)
    {
        var result = _validator.TestValidate(new ListProductsQuery(PageSize: pageSize));

        result.ShouldHaveValidationErrorFor(q => q.PageSize);
    }

    [Fact]
    public void Validate_WithPageAboveMaxPage_HasErrorForPage()
    {
        var result = _validator.TestValidate(new ListProductsQuery(Page: PaginationLimits.MaxPage + 1));

        result.ShouldHaveValidationErrorFor(q => q.Page);
    }
}
