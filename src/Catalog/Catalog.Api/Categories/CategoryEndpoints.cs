using Catalog.Application.Categories;

namespace Catalog.Api.Categories;

public static class CategoryEndpoints
{
    public static IEndpointRouteBuilder MapCategoryEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/v1/categories", ListCategories);
        return app;
    }

    private static async Task<IResult> ListCategories(ListCategoriesHandler handler, CancellationToken cancellationToken)
    {
        var categories = await handler.HandleAsync(cancellationToken);
        return Results.Ok(categories.Select(c => c.ToDto()).ToList());
    }
}
