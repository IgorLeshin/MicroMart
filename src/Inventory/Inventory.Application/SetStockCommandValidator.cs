using FluentValidation;

namespace Inventory.Application;

public sealed class SetStockCommandValidator : AbstractValidator<SetStockCommand>
{
    public SetStockCommandValidator()
    {
        RuleFor(c => c.Quantity).GreaterThanOrEqualTo(0);
    }
}
