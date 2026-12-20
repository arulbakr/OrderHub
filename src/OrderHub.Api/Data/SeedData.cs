using OrderHub.Api.Models;
using OrderHub.Api.Services;

namespace OrderHub.Api.Data;

// Demo data with well-known passwords: only loaded in Development.
public static class SeedData
{
    public static void Initialize(AppDbContext db, IPasswordService passwords, TimeProvider time)
    {
        if (db.Users.Any()) return;

        var now = time.GetUtcNow().UtcDateTime;

        var admin = new User { Email = "admin@orderhub.local", Role = Roles.Admin, CreatedAt = now };
        var alice = new User { Email = "alice@example.com", Tier = CustomerTier.Gold, CreatedAt = now };
        var bob = new User { Email = "bob@example.com", Tier = CustomerTier.Standard, CreatedAt = now };
        admin.PasswordHash = passwords.Hash(admin, "Admin123!");
        alice.PasswordHash = passwords.Hash(alice, "Alice123!");
        bob.PasswordHash = passwords.Hash(bob, "Bob123!");
        db.Users.AddRange(admin, alice, bob);

        var keyboard = new Product { Name = "Mechanical Keyboard", Price = 149.00m, Stock = 40 };
        var mouse = new Product { Name = "Wireless Mouse", Price = 59.90m, Stock = 120 };
        var monitor = new Product { Name = "27in Monitor", Price = 429.00m, Stock = 15 };
        var dock = new Product { Name = "USB-C Dock", Price = 219.50m, Stock = 25 };
        db.Products.AddRange(keyboard, mouse, monitor, dock);
        db.SaveChanges();

        db.Orders.AddRange(
            new Order
            {
                OrderNumber = "ORD-0901", UserId = alice.Id, Status = OrderStatus.Paid, Total = 491.30m, CreatedAt = now.AddDays(-2),
                Items = { new OrderItem { ProductId = keyboard.Id, Quantity = 1, UnitPrice = 149.00m }, new OrderItem { ProductId = monitor.Id, Quantity = 1, UnitPrice = 429.00m } }
            },
            new Order
            {
                OrderNumber = "ORD-0902", UserId = bob.Id, Status = OrderStatus.Pending, Total = 119.80m, CreatedAt = now.AddDays(-1),
                Items = { new OrderItem { ProductId = mouse.Id, Quantity = 2, UnitPrice = 59.90m } }
            },
            new Order
            {
                OrderNumber = "ORD-0903", UserId = bob.Id, Status = OrderStatus.Cancelled, Total = 219.50m, CreatedAt = now,
                Items = { new OrderItem { ProductId = dock.Id, Quantity = 1, UnitPrice = 219.50m } }
            },
            new Order
            {
                OrderNumber = "ORD-0904", UserId = alice.Id, Status = OrderStatus.Shipped, Total = 186.58m, CreatedAt = now,
                Items = { new OrderItem { ProductId = dock.Id, Quantity = 1, UnitPrice = 219.50m } }
            });
        db.SaveChanges();
    }
}
