using Catalog.Domain;

namespace Catalog.Api.Categories;

internal static class CategoryMappingExtensions
{
    public static CategoryDto ToDto(this Category category) => new(category.Id, category.Name);
}
