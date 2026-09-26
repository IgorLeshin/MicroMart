using FluentValidation;

namespace Catalog.Application.Products;

public sealed class BatchGetProductsQueryValidator : AbstractValidator<BatchGetProductsQuery>
{
    public BatchGetProductsQueryValidator()
    {
        RuleFor(q => q.ProductIds).NotEmpty();
        RuleFor(q => q.ProductIds)
            .Must(ids => ids.Count <= BatchLimits.MaxProductIds)
            .WithMessage($"No more than {BatchLimits.MaxProductIds} productIds are allowed per request.")
            .When(q => q.ProductIds is not null);
    }
}
