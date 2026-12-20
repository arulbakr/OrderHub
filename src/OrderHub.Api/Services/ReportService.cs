using Microsoft.EntityFrameworkCore;
using OrderHub.Api.Data;
using OrderHub.Api.Models;

namespace OrderHub.Api.Services;

// C1: registered as scoped, so every request gets its own DbContext.
public class ReportService
{
    private readonly AppDbContext _db;

    public ReportService(AppDbContext db)
    {
        _db = db;
    }

    // C10: cancelled orders are not sales, so they are left out of the count, revenue and units.
    // Pending orders still count, as before; whether they should is a business decision.
    // C11: CreatedAt is stored in UTC. The report's "day" is a calendar day in the given time zone,
    // turned into a UTC range so the filter runs in SQL.
    public async Task<SalesReport> GetDailySalesAsync(DateOnly date, TimeZoneInfo timeZone, CancellationToken ct = default)
    {
        var startUtc = TimeZoneInfo.ConvertTimeToUtc(date.ToDateTime(TimeOnly.MinValue), timeZone);
        var endUtc = TimeZoneInfo.ConvertTimeToUtc(date.AddDays(1).ToDateTime(TimeOnly.MinValue), timeZone);

        var orders = _db.Orders.AsNoTracking()
            .Where(o => o.CreatedAt >= startUtc && o.CreatedAt < endUtc && o.Status != OrderStatuses.Cancelled);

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
        _db.Orders.AnyAsync(o => o.Status == OrderStatuses.Pending, ct);
}
