using Microsoft.EntityFrameworkCore;
using OrderHub.Api.Data;
using OrderHub.Api.Models;

namespace OrderHub.Api.Services;

public class ReportingOptions
{
    public const string Section = "Reporting";

    // The business time zone that defines a reporting "day" (IANA or Windows ID).
    public string TimeZone { get; set; } = "UTC";
}

public class ReportService
{
    private readonly AppDbContext _db;

    public ReportService(AppDbContext db)
    {
        _db = db;
    }

    // Cancelled orders are not sales, so they are left out of the count, revenue and units.
    // Pending orders still count; whether they should is a business decision.
    // CreatedAt is stored in UTC. The report's "day" is a calendar day in the given time zone,
    // turned into a UTC range so the filter runs in SQL.
    public async Task<SalesReport> GetDailySalesAsync(DateOnly date, TimeZoneInfo timeZone, CancellationToken ct = default)
    {
        var startUtc = TimeZoneInfo.ConvertTimeToUtc(date.ToDateTime(TimeOnly.MinValue), timeZone);
        var endUtc = TimeZoneInfo.ConvertTimeToUtc(date.AddDays(1).ToDateTime(TimeOnly.MinValue), timeZone);

        var orders = _db.Orders.AsNoTracking()
            .Where(o => o.CreatedAt >= startUtc && o.CreatedAt < endUtc && o.Status != OrderStatus.Cancelled);

        var totals = await orders.Select(o => o.Total).ToListAsync(ct);

        var units = await orders
            .SelectMany(o => o.Items)
            .GroupBy(i => i.Product!.Name)
            .Select(g => new { Name = g.Key, Units = g.Sum(i => i.Quantity) })
            .ToDictionaryAsync(x => x.Name, x => x.Units, ct);

        return new SalesReport
        {
            Date = date,
            TimeZone = timeZone.Id,
            OrderCount = totals.Count,
            Revenue = totals.Sum(),
            UnitsByProduct = units
        };
    }

    public Task<bool> HasPendingOrdersAsync(CancellationToken ct = default) =>
        _db.Orders.AnyAsync(o => o.Status == OrderStatus.Pending, ct);
}
