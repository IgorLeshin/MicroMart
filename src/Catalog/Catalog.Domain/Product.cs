namespace Catalog.Domain;

public sealed class Product
{
    public Guid Id { get; }
    // Private set, not init-only: Edit/Hide/Show mutate an already-loaded
    // (EF-tracked) instance rather than replacing the entity, which is what
    // lets the repository just call SaveChangesAsync instead of re-mapping.
    public string Name { get; private set; }
    public string Description { get; private set; }
    public Money Price { get; private set; }
    public string ImageUrl { get; private set; }
    public Guid CategoryId { get; private set; }
    public bool IsVisible { get; private set; }

    private Product(Guid id, string name, string description, Money price, string imageUrl, Guid categoryId, bool isVisible)
    {
        Id = id;
        Name = name;
        Description = description;
        Price = price;
        ImageUrl = imageUrl;
        CategoryId = categoryId;
        IsVisible = isVisible;
    }

    // Used only by EF Core to materialize rows via backing-field access (Product has
    // no setters); application code always goes through Create/FromExisting below.
    private Product()
    {
        Id = Guid.Empty;
        Name = null!;
        Description = null!;
        Price = null!;
        ImageUrl = null!;
        CategoryId = Guid.Empty;
    }

    public static Product Create(string name, string description, Money price, string imageUrl, Guid categoryId)
    {
        EnsureValid(name, description, imageUrl, categoryId);
        return new Product(Guid.CreateVersion7(), name.Trim(), description.Trim(), price, imageUrl.Trim(), categoryId, isVisible: true);
    }

    public static Product FromExisting(
        Guid id, string name, string description, Money price, string imageUrl, Guid categoryId, bool isVisible) =>
        new(id, name, description, price, imageUrl, categoryId, isVisible);

    // Replaces every editable field at once (matches the updateProduct
    // contract, which takes a full ProductInput, not a patch) - does not
    // touch IsVisible, which has its own Hide/Show lifecycle.
    public void Edit(string name, string description, Money price, string imageUrl, Guid categoryId)
    {
        EnsureValid(name, description, imageUrl, categoryId);
        Name = name.Trim();
        Description = description.Trim();
        Price = price;
        ImageUrl = imageUrl.Trim();
        CategoryId = categoryId;
    }

    // Both idempotent (FR-CAT-03: repeating the same admin action is not an
    // error) - no domain reason to reject hiding an already-hidden product.
    public void Hide() => IsVisible = false;

    public void Show() => IsVisible = true;

    private static void EnsureValid(string name, string description, string imageUrl, Guid categoryId)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("Product name is required.", nameof(name));
        }

        if (string.IsNullOrWhiteSpace(description))
        {
            throw new ArgumentException("Product description is required.", nameof(description));
        }

        if (!IsHttpUrl(imageUrl))
        {
            throw new ArgumentException("Product image URL must be an absolute http(s) URL.", nameof(imageUrl));
        }

        if (categoryId == Guid.Empty)
        {
            throw new ArgumentException("Product must belong to a category.", nameof(categoryId));
        }
    }

    // Rejects non-http(s) schemes (javascript:, data:, file:, ...) and
    // relative paths, not just blank strings - the contract declares
    // imageUrl as `format: uri` and this is public catalog content, so an
    // admin-supplied value should never resolve to anything a browser could
    // treat as executable (security-reviewer finding: defense in depth even
    // though today's rendering as a plain <img src> isn't itself exploitable).
    private static bool IsHttpUrl(string imageUrl) =>
        Uri.TryCreate(imageUrl, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
}
