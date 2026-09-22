using FluentValidation;

namespace Catalog.Application.Products;

// Invoked explicitly by the Api endpoint before calling ListProductsHandler
// (ADR-0017: no MediatR pipeline, so no automatic validation behavior).
public sealed class ListProductsQueryValidator : AbstractValidator<ListProductsQuery>
{
    public ListProductsQueryValidator()
    {
        RuleFor(q => q.Page).InclusiveBetween(1, PaginationLimits.MaxPage);
        RuleFor(q => q.PageSize).InclusiveBetween(PaginationLimits.MinPageSize, PaginationLimits.MaxPageSize);
    }
}
