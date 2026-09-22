using Catalog.Domain;

namespace Catalog.Domain.Tests;

public class CategoryTests
{
    [Fact]
    public void Create_WithValidName_AssignsGeneratedId()
    {
        var category = Category.Create("Mugs");

        category.Id.ShouldNotBe(Guid.Empty);
        category.Name.ShouldBe("Mugs");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_WithBlankName_Throws(string name)
    {
        Should.Throw<ArgumentException>(() => Category.Create(name));
    }
}
