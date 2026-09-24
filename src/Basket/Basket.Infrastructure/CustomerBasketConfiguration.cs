using Basket.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Basket.Infrastructure;

public sealed class CustomerBasketConfiguration : IEntityTypeConfiguration<CustomerBasket>
{
    public void Configure(EntityTypeBuilder<CustomerBasket> builder)
    {
        builder.ToTable("baskets");
        builder.HasKey(b => b.Id);
        builder.Property(b => b.UpdatedAt).IsRequired();

        // One basket per user, enforced at the DB level too (defense in
        // depth against a race between two concurrent GetOrCreate calls for
        // the same never-yet-created basket).
        builder.HasIndex(b => b.UserId).IsUnique();

        // BasketItem has no identity of its own beyond (basket, productId) -
        // an owned collection, not a separate aggregate with its own
        // repository, matching the domain's "mutated only through Basket"
        // rule (BasketItem's ctor/mutators are internal).
        builder.OwnsMany(b => b.Items, items =>
        {
            items.ToTable("basket_items");
            items.WithOwner().HasForeignKey("basket_id");
            items.HasKey("basket_id", nameof(BasketItem.ProductId));
            items.Property(i => i.ProductId).ValueGeneratedNever();
        });

        builder.Navigation(b => b.Items).UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
