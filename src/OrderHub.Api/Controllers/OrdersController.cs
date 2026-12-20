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
    private readonly ILogger<OrdersController> _logger;

    public OrdersController(AppDbContext db, NotificationService notifications, OrderService orderService, ILogger<OrdersController> logger)
    {
        _db = db;
        _notifications = notifications;
        _orderService = orderService;
        _logger = logger;
    }

    [HttpGet]
    public async Task<IActionResult> GetOrders(string? status)
    {
        var orders = await _db.Orders.ToListAsync();

        if (!string.IsNullOrEmpty(status))
        {
            orders = orders.Where(o => o.Status == status).ToList();
        }

        foreach (var order in orders)
        {
            order.User = await _db.Users.FindAsync(order.UserId);
            order.Items = await _db.OrderItems.Where(i => i.OrderId == order.Id).ToListAsync();
            foreach (var item in order.Items)
            {
                item.Product = await _db.Products.FindAsync(item.ProductId);
            }
        }

        return Ok(orders);
    }

    [HttpGet("{id}")]
    public IActionResult GetOrder(int id)
    {
        var order = _db.Orders
            .Include(o => o.Items)
            .ThenInclude(i => i.Product)
            .FirstOrDefault(o => o.Id == id);

        if (order == null)
        {
            return Ok(new { error = "Order not found" });
        }

        return Ok(order);
    }

    [HttpGet("{id}/total")]
    public IActionResult GetOrderTotal(int id)
    {
        return Ok(new { total = _orderService.GetOrderTotal(id) });
    }

    [HttpGet("search")]
    public IActionResult Search(string term)
    {
        var orders = _db.Orders
            .FromSqlRaw("SELECT * FROM Orders WHERE OrderNumber LIKE '%" + term + "%'")
            .ToList();

        return Ok(orders);
    }

    [HttpPost]
    public IActionResult CreateOrder([FromBody] CreateOrderRequest request)
    {
        var userId = int.Parse(User.FindFirst(ClaimTypes.NameIdentifier)!.Value);
        var user = _db.Users.Find(userId);

        var order = new Order
        {
            OrderNumber = "ORD-" + (++_orderCounter),
            UserId = userId,
            Status = "Pending",
            CreatedAt = DateTime.Now
        };

        decimal subtotal = 0;
        foreach (var item in request.Items)
        {
            var product = _db.Products.Find(item.ProductId);
            if (product!.Stock < item.Quantity)
            {
                return Ok(new { error = $"Insufficient stock for {product.Name}" });
            }

            product.Stock -= item.Quantity;
            order.Items.Add(new OrderItem
            {
                ProductId = item.ProductId,
                Quantity = item.Quantity,
                UnitPrice = item.UnitPrice
            });
            subtotal += item.UnitPrice * item.Quantity;
            _db.SaveChanges();
        }

        decimal discount = 0;
        switch (user!.Tier)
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
        _db.SaveChanges();

        _notifications.SendOrderConfirmation(user.Email, order.OrderNumber);

        return Ok(order);
    }

    [HttpPut("{id}")]
    public IActionResult UpdateOrder(int id, [FromBody] Order updated)
    {
        var order = _db.Orders.Find(id);
        if (order == null)
        {
            return NotFound();
        }

        order.Status = updated.Status;
        order.Total = updated.Total;
        order.AttachmentPath = updated.AttachmentPath;
        _db.SaveChanges();

        return Ok(order);
    }

    [HttpPost("{id}/attachment")]
    public async Task<IActionResult> UploadAttachment(int id, IFormFile file)
    {
        Directory.CreateDirectory("uploads");
        var path = Path.Combine("uploads", file.FileName);

        using (var stream = new FileStream(path, FileMode.Create))
        {
            await file.CopyToAsync(stream);
        }

        var order = _db.Orders.Find(id);
        order!.AttachmentPath = path;
        _db.SaveChanges();

        return Ok(new { path });
    }

    [HttpDelete("{id}")]
    [Authorize(Roles = "Admin")]
    public IActionResult DeleteOrder(int id)
    {
        try
        {
            var order = _db.Orders.Find(id);
            _db.Orders.Remove(order!);
            _db.SaveChanges();
        }
        catch (Exception)
        {
        }

        return Ok();
    }
}
