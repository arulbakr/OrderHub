using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OrderHub.Api.Models;
using OrderHub.Api.Services;

namespace OrderHub.Api.Controllers;

[Route("api/orders")]
[Authorize]
public class OrdersController : ApiControllerBase
{
    private readonly OrderService _orders;

    public OrdersController(OrderService orders)
    {
        _orders = orders;
    }

    [HttpGet]
    public async Task<ActionResult<List<OrderSummaryDto>>> GetOrders(OrderStatus? status, CancellationToken ct) =>
        await _orders.ListAsync(Caller, status, ct);

    [HttpGet("{id:int}")]
    public async Task<ActionResult<OrderDetailDto>> GetOrder(int id, CancellationToken ct) =>
        await _orders.GetAsync(Caller, id, ct) is { } order ? order : NotFound();

    [HttpGet("{id:int}/total")]
    public async Task<IActionResult> GetOrderTotal(int id, CancellationToken ct) =>
        await _orders.GetLinesTotalAsync(Caller, id, ct) is { } total ? Ok(new { total }) : NotFound();

    [HttpGet("search")]
    public async Task<ActionResult<List<OrderSummaryDto>>> Search([FromQuery] string term, CancellationToken ct)
    {
        var result = await _orders.SearchAsync(Caller, term, ct);
        return result.IsSuccess ? result.Value! : Fail(result.Error!);
    }

    [HttpPost]
    public async Task<ActionResult<OrderDetailDto>> CreateOrder([FromBody] CreateOrderRequest request, CancellationToken ct)
    {
        var result = await _orders.CreateAsync(Caller, request, ct);
        return result.IsSuccess
            ? CreatedAtAction(nameof(GetOrder), new { id = result.Value!.Id }, result.Value)
            : Fail(result.Error!);
    }

    // Admin only: a customer must not be able to mark their own order as paid or shipped.
    [HttpPost("{id:int}/pay")]
    [Authorize(Roles = Roles.Admin)]
    public Task<IActionResult> MarkPaid(int id, CancellationToken ct) => ChangeStatus(id, OrderStatus.Paid, ct);

    [HttpPost("{id:int}/ship")]
    [Authorize(Roles = Roles.Admin)]
    public Task<IActionResult> MarkShipped(int id, CancellationToken ct) => ChangeStatus(id, OrderStatus.Shipped, ct);

    private async Task<IActionResult> ChangeStatus(int id, OrderStatus to, CancellationToken ct)
    {
        var result = await _orders.ChangeStatusAsync(id, to, ct);
        return result.IsSuccess ? NoContent() : Fail(result.Error!);
    }

    [HttpPost("{id:int}/attachment")]
    [RequestSizeLimit(AttachmentStorage.MaxRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = AttachmentStorage.MaxRequestBytes)]
    public async Task<ActionResult<AttachmentResponse>> UploadAttachment(int id, IFormFile file, CancellationToken ct)
    {
        var result = await _orders.AttachAsync(Caller, id, file, ct);
        return result.IsSuccess ? result.Value! : Fail(result.Error!);
    }

    [HttpDelete("{id:int}")]
    [Authorize(Roles = Roles.Admin)]
    public async Task<IActionResult> DeleteOrder(int id, CancellationToken ct) =>
        await _orders.DeleteAsync(id, ct) ? NoContent() : NotFound();
}
