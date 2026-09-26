using System.Globalization;
using Catalog.Application.Products;
using Catalog.Domain;

namespace Catalog.Api.Products;

internal static class ProductMappingExtensions
{
    public static ProductDto ToDto(this Product product) =>
        new(product.Id, product.Name, product.Description, product.Price.ToDto(), product.ImageUrl, product.CategoryId, product.IsVisible);

    public static MoneyDto ToDto(this Money money) =>
        new(money.Amount.ToString("F2", CultureInfo.InvariantCulture), money.Currency);

    public static ProductSummaryDto ToSummaryDto(this Product product) =>
        new(product.Id, product.Name, product.Price.ToDto(), product.IsVisible);

    public static ProductPageDto ToDto(this ProductPage page) =>
        new(page.Items.Select(p => p.ToDto()).ToList(), page.Page, page.PageSize, page.Total);
}
