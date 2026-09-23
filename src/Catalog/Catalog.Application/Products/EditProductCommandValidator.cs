using Catalog.Application.Categories;
using FluentValidation;

namespace Catalog.Application.Products;

// Same field rules as CreateProductCommandValidator (deliberate duplicate,
// not shared: the two commands validate independently, matching how the
// contract treats create/update as separate operations with the same body
// shape). Invoked explicitly by the Api endpoint (ADR-0017: no MediatR
// pipeline).
public sealed class EditProductCommandValidator : AbstractValidator<EditProductCommand>
{
    public EditProductCommandValidator(ICategoryRepository categoryRepository)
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
