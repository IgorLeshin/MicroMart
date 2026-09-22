using Catalog.Domain;
using Microsoft.EntityFrameworkCore;

namespace Catalog.Infrastructure;

// FR-CAT-05: idempotent, dev-only initial data. Never run on production
// (only wired up behind IsDevelopment() in Catalog.Api's Program.cs).
public sealed class CatalogSeeder(CatalogDbContext context)
{
    public async Task SeedAsync(CancellationToken cancellationToken)
    {
        if (await context.Categories.AnyAsync(cancellationToken))
        {
            return;
        }

        var mugs = Category.Create("Mugs");
        var books = Category.Create("Books");
        var stickers = Category.Create("Stickers");
        context.Categories.AddRange(mugs, books, stickers);

        context.Products.AddRange(
            Product.Create(
                "Classic Mug", "A sturdy ceramic mug for your morning coffee.",
                Money.Create(9.99m, "EUR"), "https://picsum.photos/seed/mm-mug-1/400", mugs.Id),
            Product.Create(
                "Travel Mug", "Insulated mug that keeps drinks hot for hours.",
                Money.Create(14.99m, "EUR"), "https://picsum.photos/seed/mm-mug-2/400", mugs.Id),
            Product.Create(
                "Clean Code", "A handbook of agile software craftsmanship.",
                Money.Create(24.99m, "EUR"), "https://picsum.photos/seed/mm-book-1/400", books.Id),
            Product.Create(
                "Domain-Driven Design", "Tackling complexity in the heart of software.",
                Money.Create(29.99m, "EUR"), "https://picsum.photos/seed/mm-book-2/400", books.Id),
            Product.Create(
                "Logo Sticker Pack", "A set of five vinyl stickers.",
                Money.Create(4.99m, "EUR"), "https://picsum.photos/seed/mm-sticker-1/400", stickers.Id),
            Product.Create(
                "Holographic Sticker", "A shiny holographic sticker.",
                Money.Create(2.99m, "EUR"), "https://picsum.photos/seed/mm-sticker-2/400", stickers.Id));

        await context.SaveChangesAsync(cancellationToken);
    }
}
