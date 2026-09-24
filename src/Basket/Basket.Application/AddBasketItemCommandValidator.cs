using Basket.Domain;
using FluentValidation;

namespace Basket.Application;

// Invoked explicitly by the Api endpoint before calling AddBasketItemHandler
// (ADR-0017: no MediatR pipeline). Duplicates Basket.AddItem's own quantity
// check on purpose, same reasoning Catalog's product validators document:
// turns bad input into a 400 before the domain would throw.
public sealed class AddBasketItemCommandValidator : AbstractValidator<AddBasketItemCommand>
{
    public AddBasketItemCommandValidator()
    {
        RuleFor(c => c.ProductId).NotEqual(Guid.Empty).WithMessage("'ProductId' must not be empty.");
        RuleFor(c => c.Quantity).InclusiveBetween(QuantityLimits.Min, QuantityLimits.Max);
    }
}
