using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Payment.Infrastructure;

// Used only by the `dotnet ef` CLI to generate migrations at design time; the
// running service builds PaymentDbContext through DI instead (Payment.Api).
public sealed class PaymentDbContextFactory : IDesignTimeDbContextFactory<PaymentDbContext>
{
    public PaymentDbContext CreateDbContext(string[] args)
    {
        // `dotnet ef` only needs to know the provider to read the model - it never
        // opens this connection - so fail fast instead of embedding a working
        // dev credential in source (same reasoning as InventoryDbContextFactory).
        var connectionString = Environment.GetEnvironmentVariable("PAYMENT_DB_CONNECTION")
            ?? throw new InvalidOperationException(
                "Set PAYMENT_DB_CONNECTION before running `dotnet ef` " +
                "(e.g. Host=localhost;Port=5432;Database=payment;Username=payment;Password=<local-dev-value>).");

        var optionsBuilder = new DbContextOptionsBuilder<PaymentDbContext>()
            .UseNpgsql(connectionString)
            .UseSnakeCaseNamingConvention();

        return new PaymentDbContext(optionsBuilder.Options);
    }
}
