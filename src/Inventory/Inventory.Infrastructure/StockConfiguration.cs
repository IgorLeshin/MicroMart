using Inventory.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Inventory.Infrastructure;

public sealed class StockConfiguration : IEntityTypeConfiguration<Stock>
{
    public void Configure(EntityTypeBuilder<Stock> builder)
    {
        // Last line of defense behind the domain checks (security review,
        // step 4): no code path may ever persist a negative level.
        builder.ToTable("stocks", t => t.HasCheckConstraint("ck_stocks_quantity_non_negative", "quantity >= 0"));
        builder.HasKey(s => s.ProductId);
        builder.Property(s => s.ProductId).ValueGeneratedNever();
        builder.Property(s => s.Quantity).IsRequired();
        builder.Property(s => s.UpdatedAt).IsRequired();
    }
}
