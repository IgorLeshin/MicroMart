using Basket.Domain;
using Microsoft.EntityFrameworkCore;

namespace Basket.Infrastructure;

public sealed class BasketDbContext(DbContextOptions<BasketDbContext> options) : DbContext(options)
{
    public DbSet<CustomerBasket> Baskets => Set<CustomerBasket>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(BasketDbContext).Assembly);
    }
}
