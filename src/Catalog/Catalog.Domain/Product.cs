namespace Catalog.Domain;

public sealed class Product
{
    public Guid Id { get; }
    public string Name { get; }
    public string Description { get; }
    public Money Price { get; }
    public string ImageUrl { get; }
    public Guid CategoryId { get; }

    private Product(Guid id, string name, string description, Money price, string imageUrl, Guid categoryId)
    {
        Id = id;
        Name = name;
        Description = description;
        Price = price;
        ImageUrl = imageUrl;
        CategoryId = categoryId;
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

        return new Product(Guid.CreateVersion7(), name.Trim(), description.Trim(), price, imageUrl.Trim(), categoryId);
    }

    public static Product FromExisting(Guid id, string name, string description, Money price, string imageUrl, Guid categoryId) =>
        new(id, name, description, price, imageUrl, categoryId);
}
