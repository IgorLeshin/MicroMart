using Basket.Domain;
using FluentValidation;

namespace Basket.Application;

public sealed class SetBasketItemQuantityCommandValidator : AbstractValidator<SetBasketItemQuantityCommand>
{
    public SetBasketItemQuantityCommandValidator()
    {
        RuleFor(c => c.Quantity).InclusiveBetween(QuantityLimits.Min, QuantityLimits.Max);
    }
}
