using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using OrderHub.Api.Data;
using OrderHub.Api.Models;
using OrderHub.Api.Services;

namespace OrderHub.Api.Controllers;

[ApiController]
[Route("api/orders")]
[Authorize]
public class OrdersController : ControllerBase
{
    private static int _orderCounter = 1000;

    private readonly AppDbContext _db;
    private readonly NotificationService _notifications;
    private readonly OrderService _orderService;
    private readonly AttachmentStorage _attachments;

    public OrdersController(AppDbContext db, NotificationService notifications, OrderService orderService,
        AttachmentStorage attachments)
    {
        _db = db;
        _notifications = notifications;
        _orderService = orderService;
        _attachments = attachments;
    }

    private int CurrentUserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private bool IsAdmin => User.IsInRole(Roles.Admin);

    // S3 / S4: the orders this caller may see. Customers see their own; admins see all.
    private IQueryable<Order> VisibleOrders()
    {
        var orders = _db.Orders.AsNoTracking();
        if (IsAdmin) return orders;
        var userId = CurrentUserId;
        return orders.Where(o => o.UserId == userId);
    }

    private static IQueryable<OrderSummaryDto> ToSummary(IQueryable<Order> orders) =>
        orders.Select(o => new OrderSummaryDto(o.Id, o.OrderNumber, o.UserId, o.Status, o.Total, o.CreatedAt, o.Items.Count));

    // S4 / S11: scoped to the caller and projected to a DTO, so no User entity or PasswordHash is returned.
    [HttpGet]
    public async Task<ActionResult<List<OrderSummaryDto>>> GetOrders(string? status, CancellationToken ct)
    {
        var orders = VisibleOrders();
        if (!string.IsNullOrEmpty(status))
        {
            orders = orders.Where(o => o.Status == status);
        }

        return await ToSummary(orders.OrderByDescending(o => o.CreatedAt)).ToListAsync(ct);
    }

    // S3: another customer's order returns 404, so IDs that exist are not revealed.
    [HttpGet("{id:int}")]
    public async Task<ActionResult<OrderDetailDto>> GetOrder(int id, CancellationToken ct)
    {
        var order = await VisibleOrders()
            .Where(o => o.Id == id)
            .Select(o => new OrderDetailDto(
                o.Id, o.OrderNumber, o.UserId, o.Status, o.Total, o.CreatedAt,
                o.AttachmentPath != null,
                o.Items.Select(i => new OrderItemDto(i.ProductId, i.Product!.Name, i.Quantity, i.UnitPrice)).ToList()))
            .FirstOrDefaultAsync(ct);

        return order is null ? NotFound() : order;
    }

    [HttpGet("{id:int}/total")]
    public async Task<IActionResult> GetOrderTotal(int id, CancellationToken ct)
    {
        // S3: check ownership before revealing anything about the order.
        if (!await VisibleOrders().AnyAsync(o => o.Id == id, ct))
        {
            return NotFound();
        }

        return Ok(new { total = await _orderService.GetOrderTotalAsync(id) });
    }

    // S1: LINQ with a parameterised LIKE instead of string-built SQL, and scoped to the caller.
    [HttpGet("search")]
    public async Task<ActionResult<List<OrderSummaryDto>>> Search([FromQuery] string term, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(term) || term.Length > 50)
        {
            return ValidationProblem("Search term must be 1 to 50 characters.");
        }

        // Treat %, _ and \ in the term as literal characters, not wildcards.
        var escaped = term.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_");
        var orders = VisibleOrders().Where(o => EF.Functions.Like(o.OrderNumber, $"%{escaped}%", @"\"));

        return await ToSummary(orders.OrderByDescending(o => o.CreatedAt)).ToListAsync(ct);
    }

    [HttpPost]
    public async Task<ActionResult<OrderDetailDto>> CreateOrder([FromBody] CreateOrderRequest request, CancellationToken ct)
    {
        // S6: one line per product.
        if (request.Items.GroupBy(i => i.ProductId).Any(g => g.Count() > 1))
        {
            return ValidationProblem("Each product can appear only once in an order.");
        }

        var user = await _db.Users.FindAsync(new object[] { CurrentUserId }, ct);
        if (user is null)
        {
            return Unauthorized();
        }

        var productIds = request.Items.Select(i => i.ProductId).ToList();
        var products = await _db.Products.Where(p => productIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id, ct);

        // Validate every line before changing any stock.
        foreach (var item in request.Items)
        {
            if (!products.TryGetValue(item.ProductId, out var product))
            {
                return ValidationProblem($"Product {item.ProductId} does not exist.");
            }
            if (product.Stock < item.Quantity)
            {
                return ValidationProblem($"Insufficient stock for {product.Name}.");
            }
        }

        var order = new Order
        {
            OrderNumber = "ORD-" + Interlocked.Increment(ref _orderCounter),
            UserId = user.Id,
            Status = OrderStatuses.Pending,
            CreatedAt = DateTime.Now
        };

        decimal subtotal = 0;
        foreach (var item in request.Items)
        {
            var product = products[item.ProductId];
            product.Stock -= item.Quantity;
            // S5: the unit price always comes from the catalogue, never from the request.
            order.Items.Add(new OrderItem
            {
                ProductId = product.Id,
                Quantity = item.Quantity,
                UnitPrice = product.Price
            });
            subtotal += product.Price * item.Quantity;
        }

        decimal discount = 0;
        switch (user.Tier)
        {
            case "Gold":
                discount = subtotal * 0.15m;
                break;
            case "Silver":
                discount = subtotal * 0.10m;
                break;
            case "Standard":
                if (subtotal > 500)
                {
                    discount = 25;
                }
                break;
        }

        order.Total = subtotal - discount;
        _db.Orders.Add(order);
        await _db.SaveChangesAsync(ct); // stock and order saved together

        _notifications.SendOrderConfirmation(user.Email, order.OrderNumber);

        var dto = new OrderDetailDto(order.Id, order.OrderNumber, order.UserId, order.Status, order.Total,
            order.CreatedAt, false,
            order.Items.Select(i => new OrderItemDto(i.ProductId, products[i.ProductId].Name, i.Quantity, i.UnitPrice)).ToList());

        return CreatedAtAction(nameof(GetOrder), new { id = order.Id }, dto);
    }

    // S8: the generic PUT that let a client set Total, Status and AttachmentPath is gone.
    // Status changes are explicit commands that follow Pending -> Paid -> Shipped.
    // Admin only: a customer must not be able to mark their own order as paid.
    // (Cancel is README Feature 1 and is not added here.)
    [HttpPost("{id:int}/pay")]
    [Authorize(Roles = Roles.Admin)]
    public Task<IActionResult> MarkPaid(int id, CancellationToken ct) =>
        ChangeStatus(id, from: OrderStatuses.Pending, to: OrderStatuses.Paid, ct);

    [HttpPost("{id:int}/ship")]
    [Authorize(Roles = Roles.Admin)]
    public Task<IActionResult> MarkShipped(int id, CancellationToken ct) =>
        ChangeStatus(id, from: OrderStatuses.Paid, to: OrderStatuses.Shipped, ct);

    private async Task<IActionResult> ChangeStatus(int id, string from, string to, CancellationToken ct)
    {
        var order = await _db.Orders.FindAsync(new object[] { id }, ct);
        if (order is null)
        {
            return NotFound();
        }
        if (order.Status != from)
        {
            return Problem(statusCode: StatusCodes.Status409Conflict,
                title: $"Cannot move an order from {order.Status} to {to}.");
        }

        order.Status = to;
        await _db.SaveChangesAsync(ct);
        return NoContent();
    }

    // S17: ownership check, size and type limits, a generated file name and storage outside the content root.
    [HttpPost("{id:int}/attachment")]
    [RequestSizeLimit(AttachmentStorage.MaxRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = AttachmentStorage.MaxRequestBytes)]
    public async Task<ActionResult<AttachmentResponse>> UploadAttachment(int id, IFormFile file, CancellationToken ct)
    {
        var order = await _db.Orders.FindAsync(new object[] { id }, ct);
        if (order is null || (!IsAdmin && order.UserId != CurrentUserId))
        {
            return NotFound();
        }

        var (fileName, error) = await _attachments.SaveAsync(file, ct);
        if (error is not null)
        {
            return ValidationProblem(error);
        }

        // Only the generated name is stored; the server path is never returned.
        order.AttachmentPath = fileName;
        await _db.SaveChangesAsync(ct);

        return Ok(new AttachmentResponse(fileName!, file.Length));
    }

    [HttpDelete("{id:int}")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> DeleteOrder(int id, CancellationToken ct)
    {
        var order = await _db.Orders.FindAsync(new object[] { id }, ct);
        if (order is null)
        {
            return NotFound();
        }

        _db.Orders.Remove(order);
        await _db.SaveChangesAsync(ct);
        return NoContent();
    }
}
