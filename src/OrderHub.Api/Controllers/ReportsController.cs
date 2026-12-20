using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using OrderHub.Api.Models;
using OrderHub.Api.Services;

namespace OrderHub.Api.Controllers;

public class ReportingOptions
{
    public const string Section = "Reporting";

    // C11: the business time zone that defines a reporting "day" (IANA or Windows ID).
    public string TimeZone { get; set; } = "UTC";
}

[ApiController]
[Route("api/reports")]
[Authorize(Roles = Roles.Admin)]
public class ReportsController : ControllerBase
{
    private readonly ReportService _reports;
    private readonly TimeProvider _time;
    private readonly ReportingOptions _options;

    public ReportsController(ReportService reports, TimeProvider time, IOptions<ReportingOptions> options)
    {
        _reports = reports;
        _time = time;
        _options = options.Value;
    }

    // GET /api/reports/daily?date=2026-12-20&timeZone=Asia/Singapore
    [HttpGet("daily")]
    public async Task<ActionResult<SalesReport>> Daily(DateOnly? date, string? timeZone, CancellationToken ct)
    {
        if (!TimeZoneInfo.TryFindSystemTimeZoneById(timeZone ?? _options.TimeZone, out var zone))
        {
            return ValidationProblem($"Unknown time zone '{timeZone}'.");
        }

        var day = date ?? DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(_time.GetUtcNow(), zone).DateTime);
        return await _reports.GetDailySalesAsync(day, zone, ct);
    }

    [HttpGet("pending")]
    public async Task<IActionResult> HasPending(CancellationToken ct)
    {
        return Ok(new { hasPending = await _reports.HasPendingOrdersAsync(ct) });
    }
}
