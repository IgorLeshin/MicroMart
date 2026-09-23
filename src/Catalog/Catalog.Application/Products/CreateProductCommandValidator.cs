using Catalog.Application.Categories;
using FluentValidation;

namespace Catalog.Application.Products;

// Invoked explicitly by the Api endpoint before calling CreateProductHandler
// (ADR-0017: no MediatR pipeline, so no automatic validation behavior).
// Duplicates Product.Create's own checks on purpose: this runs first and
// turns bad input into a 400 instead of letting Product.Create throw
// ArgumentException, which the Api's exception handler would otherwise turn
// into a generic 500.
public sealed class CreateProductCommandValidator : AbstractValidator<CreateProductCommand>
{
    public CreateProductCommandValidator(ICategoryRepository categoryRepository)
    {
        RuleFor(c => c.Name)
            .Cascade(CascadeMode.Stop)
            .Must(v => !string.IsNullOrWhiteSpace(v)).WithMessage("'Name' must not be empty.")
            .MaximumLength(200);
        RuleFor(c => c.Description)
            .Cascade(CascadeMode.Stop)
            .Must(v => !string.IsNullOrWhiteSpace(v)).WithMessage("'Description' must not be empty.")
            .MaximumLength(4000);
        RuleFor(c => c.ImageUrl)
            .Cascade(CascadeMode.Stop)
            .Must(v => !string.IsNullOrWhiteSpace(v)).WithMessage("'ImageUrl' must not be empty.")
            .MaximumLength(2048)
            // Scheme allow-list, not just "non-empty" - mirrors Product.EnsureValid
            // (security-reviewer: the contract declares format: uri, and this is
            // public catalog content an admin writes and every visitor renders).
            .Must(BeAnHttpUrl).WithMessage("'ImageUrl' must be an absolute http(s) URL.");
        RuleFor(c => c.PriceAmount).GreaterThanOrEqualTo(0);
        RuleFor(c => c.PriceCurrency)
            .Matches("^[A-Za-z]{3}$")
            .WithMessage("'PriceCurrency' must be a 3-letter ISO 4217 code.");
        RuleFor(c => c.CategoryId)
            .Cascade(CascadeMode.Stop)
            .NotEqual(Guid.Empty).WithMessage("Product must belong to a category.")
            .MustAsync((id, cancellationToken) => categoryRepository.ExistsAsync(id, cancellationToken))
            .WithMessage("Category does not exist.");
    }

    private static bool BeAnHttpUrl(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
}
