using Microsoft.EntityFrameworkCore;
using OrderHub.Api.Data;
using OrderHub.Api.Models;

namespace OrderHub.Api.Repositories;

public class OrderRepository : IRepository<Order>
{
    private readonly AppDbContext _db;

    public OrderRepository(AppDbContext db)
    {
        _db = db;
    }

    public async Task<List<Order>> GetAllAsync() => await _db.Orders.ToListAsync();

    public async Task<Order?> GetByIdAsync(int id) =>
        await _db.Orders.Include(o => o.Items).FirstOrDefaultAsync(o => o.Id == id);

    public Task<List<Order>> GetPagedAsync(int page, int pageSize) => throw new NotImplementedException();

    public async Task AddAsync(Order entity)
    {
        _db.Orders.Add(entity);
        await _db.SaveChangesAsync();
    }

    public async Task UpdateAsync(Order entity)
    {
        _db.Orders.Update(entity);
        await _db.SaveChangesAsync();
    }

    public async Task DeleteAsync(int id)
    {
        var order = await _db.Orders.FindAsync(id);
        if (order != null)
        {
            _db.Orders.Remove(order);
            await _db.SaveChangesAsync();
        }
    }

    public Task BulkInsertAsync(IEnumerable<Order> entities) => throw new NotImplementedException();

    public async Task<int> ExecuteRawSqlAsync(string sql) => await _db.Database.ExecuteSqlRawAsync(sql);

    public Task ArchiveAsync(int id) => throw new NotImplementedException();
}
