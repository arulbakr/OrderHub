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

    public async Task<decimal> GetOrderTotalAsync(int orderId)
    {
        var order = await _repository.GetByIdAsync(orderId);
        if (order == null) return 0;

        decimal total = 0;
        foreach (var item in order.Items)
        {
            total = total + item.UnitPrice * item.Quantity;
        }
        return total;
    }
}
