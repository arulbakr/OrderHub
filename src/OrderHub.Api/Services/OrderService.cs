using Microsoft.EntityFrameworkCore;
using OrderHub.Api.Data;
using OrderHub.Api.Models;

namespace OrderHub.Api.Services;

public class OrderService
{
    private readonly AppDbContext _db;
    private readonly IDiscountPolicy _discounts;
    private readonly NotificationQueue _notifications;
    private readonly AttachmentStorage _attachments;
    private readonly TimeProvider _time;
    private readonly ILogger<OrderService> _logger;

    public OrderService(AppDbContext db, IDiscountPolicy discounts, NotificationQueue notifications,
        AttachmentStorage attachments, TimeProvider time, ILogger<OrderService> logger)
    {
        _db = db;
        _discounts = discounts;
        _notifications = notifications;
        _attachments = attachments;
        _time = time;
        _logger = logger;
    }

    // Customers see only their own orders; admins see all. Anything outside this is reported as not found,
    // so callers can't probe which order IDs exist.
    private IQueryable<Order> VisibleTo(CurrentUser user)
    {
        var orders = _db.Orders.AsNoTracking();
        return user.IsAdmin ? orders : orders.Where(o => o.UserId == user.Id);
    }

    private static IQueryable<OrderSummaryDto> ToSummary(IQueryable<Order> orders) =>
        orders
            .OrderByDescending(o => o.CreatedAt).ThenByDescending(o => o.Id)
            .Select(o => new OrderSummaryDto(o.Id, o.OrderNumber, o.UserId, o.Status, o.Total, o.CreatedAt, o.Items.Count));

    public Task<List<OrderSummaryDto>> ListAsync(CurrentUser user, OrderStatus? status, CancellationToken ct = default)
    {
        var orders = VisibleTo(user);
        if (status is not null)
        {
            orders = orders.Where(o => o.Status == status);
        }
        return ToSummary(orders).ToListAsync(ct);
    }

    public Task<OrderDetailDto?> GetAsync(CurrentUser user, int id, CancellationToken ct = default) =>
        VisibleTo(user)
            .Where(o => o.Id == id)
            .Select(o => new OrderDetailDto(
                o.Id, o.OrderNumber, o.UserId, o.Status, o.Total, o.CreatedAt,
                o.AttachmentPath != null,
                o.Items.Select(i => new OrderItemDto(i.ProductId, i.Product!.Name, i.Quantity, i.UnitPrice)).ToList()))
            .FirstOrDefaultAsync(ct);

    // The pre-discount sum of the order lines.
    public async Task<decimal?> GetLinesTotalAsync(CurrentUser user, int id, CancellationToken ct = default)
    {
        var lines = await VisibleTo(user)
            .Where(o => o.Id == id)
            .Select(o => o.Items.Select(i => new { i.UnitPrice, i.Quantity }).ToList())
            .FirstOrDefaultAsync(ct);

        return lines?.Sum(l => l.UnitPrice * l.Quantity);
    }

    public async Task<Result<List<OrderSummaryDto>>> SearchAsync(CurrentUser user, string term, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(term) || term.Length > 50)
        {
            return Error.Invalid("Search term must be 1 to 50 characters.");
        }

        // Parameterised LIKE; %, _ and \ in the term are matched literally.
        var escaped = term.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_");
        var orders = VisibleTo(user).Where(o => EF.Functions.Like(o.OrderNumber, $"%{escaped}%", @"\"));
        return await ToSummary(orders).ToListAsync(ct);
    }

    public async Task<Result<OrderDetailDto>> CreateAsync(CurrentUser caller, CreateOrderRequest request, CancellationToken ct = default)
    {
        if (request.Items.Count == 0)
        {
            return Error.Invalid("An order needs at least one item.");
        }
        if (request.Items.Any(i => i.Quantity <= 0))
        {
            return Error.Invalid("Quantities must be positive.");
        }
        if (request.Items.GroupBy(i => i.ProductId).Any(g => g.Count() > 1))
        {
            return Error.Invalid("Each product can appear only once in an order.");
        }

        var user = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == caller.Id, ct);
        if (user is null)
        {
            return new Error(ErrorKind.Unauthorized, "Unknown user.");
        }

        var productIds = request.Items.Select(i => i.ProductId).ToList();
        var products = await _db.Products.AsNoTracking()
            .Where(p => productIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, ct);

        foreach (var item in request.Items)
        {
            if (!products.TryGetValue(item.ProductId, out var product))
            {
                return Error.Invalid($"Product {item.ProductId} does not exist.");
            }
            if (product.Stock < item.Quantity)
            {
                return Error.Invalid($"Insufficient stock for {product.Name}.");
            }
        }

        // Prices always come from the catalogue, never from the client.
        var subtotal = request.Items.Sum(i => products[i.ProductId].Price * i.Quantity);
        var total = subtotal - _discounts.DiscountFor(user.Tier, subtotal);

        // Stock and order are written in one transaction: any failure leaves both untouched.
        await using var tx = await _db.Database.BeginTransactionAsync(ct);

        foreach (var item in request.Items)
        {
            // Conditional update, so concurrent orders can't both take the last units.
            var reserved = await _db.Products
                .Where(p => p.Id == item.ProductId && p.Stock >= item.Quantity)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.Stock, p => p.Stock - item.Quantity), ct);

            if (reserved == 0)
            {
                await tx.RollbackAsync(ct);
                return Error.Invalid($"Insufficient stock for {products[item.ProductId].Name}.");
            }
        }

        var order = new Order
        {
            // Temporary unique value; replaced by a number derived from the database ID below.
            OrderNumber = "NEW-" + Guid.NewGuid().ToString("N"),
            UserId = user.Id,
            Status = OrderStatus.Pending,
            Total = total,
            CreatedAt = _time.GetUtcNow().UtcDateTime,
            Items = request.Items.Select(i => new OrderItem
            {
                ProductId = i.ProductId,
                Quantity = i.Quantity,
                UnitPrice = products[i.ProductId].Price
            }).ToList()
        };

        _db.Orders.Add(order);
        await _db.SaveChangesAsync(ct);

        order.OrderNumber = $"ORD-{order.Id:D6}";
        await _db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        _logger.LogInformation("Order {OrderNumber} created for user {UserId}, total {Total}", order.OrderNumber, user.Id, total);

        if (!_notifications.TryEnqueue(new OrderConfirmation(user.Email, order.OrderNumber)))
        {
            _logger.LogError("Notification queue is full; confirmation for {OrderNumber} was not queued", order.OrderNumber);
        }

        return new OrderDetailDto(order.Id, order.OrderNumber, order.UserId, order.Status, order.Total,
            order.CreatedAt, HasAttachment: false,
            order.Items.Select(i => new OrderItemDto(i.ProductId, products[i.ProductId].Name, i.Quantity, i.UnitPrice)).ToList());
    }

    // Only the transitions in OrderStatusRules are allowed. Authorisation is the caller's job.
    public async Task<Result<OrderStatus>> ChangeStatusAsync(int id, OrderStatus to, CancellationToken ct = default)
    {
        var order = await _db.Orders.FirstOrDefaultAsync(o => o.Id == id, ct);
        if (order is null)
        {
            return Error.NotFound();
        }
        if (!OrderStatusRules.CanMove(order.Status, to))
        {
            return Error.Conflict($"Cannot move an order from {order.Status} to {to}.");
        }

        var from = order.Status;
        order.Status = to;
        await _db.SaveChangesAsync(ct);

        _logger.LogInformation("Order {OrderId} moved from {From} to {To}", id, from, to);
        return to;
    }

    public async Task<Result<AttachmentResponse>> AttachAsync(CurrentUser user, int id, IFormFile file, CancellationToken ct = default)
    {
        var order = await _db.Orders.FirstOrDefaultAsync(o => o.Id == id, ct);
        if (order is null || (!user.IsAdmin && order.UserId != user.Id))
        {
            return Error.NotFound();
        }

        var (fileName, error) = await _attachments.SaveAsync(file, ct);
        if (error is not null)
        {
            return Error.Invalid(error);
        }

        // Only the generated name is stored; the server path is never exposed.
        order.AttachmentPath = fileName;
        await _db.SaveChangesAsync(ct);
        return new AttachmentResponse(fileName!, file.Length);
    }

    public async Task<bool> DeleteAsync(int id, CancellationToken ct = default) =>
        await _db.Orders.Where(o => o.Id == id).ExecuteDeleteAsync(ct) > 0;
}
