using OrderHub.Api.Models;
using OrderHub.Api.Repositories;

namespace OrderHub.Api.Services;

public class OrderService
{
    private readonly IRepository<Order> _repository;

    public OrderService(IRepository<Order> repository)
    {
        _repository = repository;
    }

    public decimal GetOrderTotal(int orderId)
    {
        var order = _repository.GetByIdAsync(orderId).Result;
        if (order == null) return 0;

        decimal total = 0;
        foreach (var item in order.Items)
        {
            total = total + item.UnitPrice * item.Quantity;
        }
        return total;
    }
}
