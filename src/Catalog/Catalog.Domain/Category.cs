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

    // Used only by EF Core to materialize rows via backing-field access (Category has
    // no setters); application code always goes through Create/FromExisting below.
    private Category()
    {
        Id = Guid.Empty;
        Name = null!;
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
