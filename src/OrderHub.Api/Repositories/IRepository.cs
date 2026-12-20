namespace OrderHub.Api.Repositories;

public interface IRepository<T> where T : class
{
    Task<List<T>> GetAllAsync();
    Task<T?> GetByIdAsync(int id);
    Task<List<T>> GetPagedAsync(int page, int pageSize);
    Task AddAsync(T entity);
    Task UpdateAsync(T entity);
    Task DeleteAsync(int id);
    Task BulkInsertAsync(IEnumerable<T> entities);
    Task<int> ExecuteRawSqlAsync(string sql);
    Task ArchiveAsync(int id);
}
