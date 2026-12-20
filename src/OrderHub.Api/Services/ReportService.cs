using Microsoft.EntityFrameworkCore;
using OrderHub.Api.Data;
using OrderHub.Api.Models;

namespace OrderHub.Api.Services;

public class ReportService
{
    private readonly AppDbContext _db;

    public ReportService(AppDbContext db)
    {
        _db = db;
    }

    public SalesReport GetDailySales(DateTime date)
    {
        var orders = _db.Orders
            .Include(o => o.Items)
            .ThenInclude(i => i.Product)
            .ToList()
            .Where(o => o.CreatedAt.Date == date.Date)
            .ToList();

        var report = new SalesReport
        {
            Date = date.Date,
            OrderCount = orders.Count,
            Revenue = orders.Sum(o => o.Total)
        };

        foreach (var order in orders)
        {
            foreach (var item in order.Items)
            {
                if (item.Product != null)
                {
                    if (report.UnitsByProduct.ContainsKey(item.Product.Name))
                    {
                        report.UnitsByProduct[item.Product.Name] += item.Quantity;
                    }
                    else
                    {
                        report.UnitsByProduct[item.Product.Name] = item.Quantity;
                    }
                }
            }
        }

        return report;
    }

    public bool HasPendingOrders()
    {
        return _db.Orders.Where(o => o.Status == "Pending").Count() > 0;
    }
}
