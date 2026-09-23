using Catalog.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Catalog.Infrastructure;

public sealed class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> builder)
    {
        builder.ToTable("products");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Name).HasMaxLength(200).IsRequired();
        builder.Property(p => p.Description).HasMaxLength(2000).IsRequired();
        builder.Property(p => p.ImageUrl).HasMaxLength(2048).IsRequired();
        builder.Property(p => p.IsVisible).HasDefaultValue(true);

        // Money is a value object (no identity): mapped inline via EF's complex-type
        // feature (06-api-and-event-conventions.md: numeric(18,2) + ISO currency code).
        builder.ComplexProperty(p => p.Price, price =>
        {
            price.Property(m => m.Amount).HasPrecision(18, 2);
            price.Property(m => m.Currency).HasMaxLength(3);
        });

        // FK by id only, no navigation property: Product deliberately doesn't hold a
        // Category reference (matches the domain model and the OpenAPI contract).
        // Restrict, not EF's default Cascade: deleting a category must not silently
        // wipe its products (admin CRUD for categories/products lands in phase 2).
        builder.HasOne<Category>().WithMany().HasForeignKey(p => p.CategoryId).IsRequired().OnDelete(DeleteBehavior.Restrict);
    }
}
