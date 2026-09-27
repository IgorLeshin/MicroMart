using FluentValidation;

namespace Order.Application;

// Invoked explicitly by the Api endpoint before calling ListOrdersHandler
// (ADR-0017: no MediatR pipeline, so no automatic validation behavior).
public sealed class ListOrdersQueryValidator : AbstractValidator<ListOrdersQuery>
{
    public ListOrdersQueryValidator()
    {
        RuleFor(q => q.Page).InclusiveBetween(1, PaginationLimits.MaxPage);
        RuleFor(q => q.PageSize).InclusiveBetween(PaginationLimits.MinPageSize, PaginationLimits.MaxPageSize);
    }
}
