using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using OrderHub.Api.Services;

namespace OrderHub.Api.Controllers;

[ApiController]
[Route("api/reports")]
[Authorize(Roles = "Admin")]
public class ReportsController : ControllerBase
{
    private readonly ReportService _reports;

    public ReportsController(ReportService reports)
    {
        _reports = reports;
    }

    [HttpGet("daily")]
    public IActionResult Daily(DateTime? date)
    {
        return Ok(_reports.GetDailySales(date ?? DateTime.Now));
    }

    [HttpGet("pending")]
    public IActionResult HasPending()
    {
        return Ok(new { hasPending = _reports.HasPendingOrders() });
    }
}
