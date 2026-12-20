using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using OrderHub.Api.Models;

namespace OrderHub.Api.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<User> Users => Set<User>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderItem> OrderItems => Set<OrderItem>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // C12: money stays decimal (EF's SQLite provider stores it as TEXT), not binary floating point.

        // C13: tier stored as its name.
        modelBuilder.Entity<User>().Property(u => u.Tier).HasConversion<string>().HasMaxLength(20);

        // C14: one account per email, enforced by the database rather than a racy check.
        modelBuilder.Entity<User>().HasIndex(u => u.Email).IsUnique();

        // C4: order numbers must be unique.
        modelBuilder.Entity<Order>().HasIndex(o => o.OrderNumber).IsUnique();
    }

    // C11: every DateTime is UTC. SQLite keeps no kind, so mark values as UTC when they are read back.
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcDateTimeConverter>();
    }

    private sealed class UtcDateTimeConverter : ValueConverter<DateTime, DateTime>
    {
        public UtcDateTimeConverter()
            : base(
                v => v.Kind == DateTimeKind.Utc ? v : v.ToUniversalTime(),
                v => DateTime.SpecifyKind(v, DateTimeKind.Utc))
        {
        }
    }
}
