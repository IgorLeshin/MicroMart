namespace Catalog.Domain;

public sealed class Product
{
    public Guid Id { get; }
    public string Name { get; }
    public string Description { get; }
    public Money Price { get; }
    public string ImageUrl { get; }
    public Guid CategoryId { get; }
    // Private set, not init-only: Hide/Show mutate it on an already-loaded
    // (EF-tracked) instance rather than replacing the entity, which is what
    // lets the repository just call SaveChangesAsync instead of re-mapping.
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
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("Product name is required.", nameof(name));
        }

        if (string.IsNullOrWhiteSpace(description))
        {
            throw new ArgumentException("Product description is required.", nameof(description));
        }

        if (string.IsNullOrWhiteSpace(imageUrl))
        {
            throw new ArgumentException("Product image URL is required.", nameof(imageUrl));
        }

        if (categoryId == Guid.Empty)
        {
            throw new ArgumentException("Product must belong to a category.", nameof(categoryId));
        }

        return new Product(Guid.CreateVersion7(), name.Trim(), description.Trim(), price, imageUrl.Trim(), categoryId, isVisible: true);
    }

    public static Product FromExisting(
        Guid id, string name, string description, Money price, string imageUrl, Guid categoryId, bool isVisible) =>
        new(id, name, description, price, imageUrl, categoryId, isVisible);

    // Both idempotent (FR-CAT-03: repeating the same admin action is not an
    // error) - no domain reason to reject hiding an already-hidden product.
    public void Hide() => IsVisible = false;

    public void Show() => IsVisible = true;
}
