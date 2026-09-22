namespace Catalog.Domain;

public sealed class Category
{
    public Guid Id { get; }
    public string Name { get; }

    private Category(Guid id, string name)
    {
        Id = id;
        Name = name;
    }

    public static Category Create(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("Category name is required.", nameof(name));
        }

        return new Category(Guid.CreateVersion7(), name.Trim());
    }

    public static Category FromExisting(Guid id, string name) => new(id, name);
}
