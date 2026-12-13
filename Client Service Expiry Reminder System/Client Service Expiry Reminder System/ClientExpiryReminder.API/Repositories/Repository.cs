using System.Linq.Expressions;
using ClientExpiryReminder.API.Data;
using Microsoft.EntityFrameworkCore;

namespace ClientExpiryReminder.API.Repositories;

/// <summary>
/// Basic persistence operations shared by all entities. Entity-specific queries live in
/// dedicated repositories (e.g. <c>IClientRepository</c>) that extend this one.
/// All repositories in a request share one scoped <see cref="AppDbContext"/>, so
/// <see cref="SaveChangesAsync"/> commits every pending change in that request.
/// </summary>
public interface IRepository<TEntity> where TEntity : class
{
    /// <summary>No-tracking query for reads.</summary>
    IQueryable<TEntity> Query();

    Task<TEntity?> GetByIdAsync(object id, CancellationToken cancellationToken = default);
    Task<List<TEntity>> ListAsync(Expression<Func<TEntity, bool>>? predicate = null, CancellationToken cancellationToken = default);
    Task<bool> AnyAsync(Expression<Func<TEntity, bool>> predicate, CancellationToken cancellationToken = default);
    Task<int> CountAsync(CancellationToken cancellationToken = default);
    Task AddAsync(TEntity entity, CancellationToken cancellationToken = default);
    void Update(TEntity entity);
    void Remove(TEntity entity);
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}

public class Repository<TEntity>(AppDbContext db) : IRepository<TEntity> where TEntity : class
{
    protected AppDbContext Db { get; } = db;
    protected DbSet<TEntity> Set { get; } = db.Set<TEntity>();

    public IQueryable<TEntity> Query() => Set.AsNoTracking();

    public async Task<TEntity?> GetByIdAsync(object id, CancellationToken cancellationToken = default) =>
        await Set.FindAsync([id], cancellationToken);

    public Task<List<TEntity>> ListAsync(Expression<Func<TEntity, bool>>? predicate = null, CancellationToken cancellationToken = default) =>
        (predicate is null ? Set.AsNoTracking() : Set.AsNoTracking().Where(predicate)).ToListAsync(cancellationToken);

    public Task<bool> AnyAsync(Expression<Func<TEntity, bool>> predicate, CancellationToken cancellationToken = default) =>
        Set.AnyAsync(predicate, cancellationToken);

    public Task<int> CountAsync(CancellationToken cancellationToken = default) => Set.CountAsync(cancellationToken);

    public async Task AddAsync(TEntity entity, CancellationToken cancellationToken = default) =>
        await Set.AddAsync(entity, cancellationToken);

    public void Update(TEntity entity) => Set.Update(entity);

    public void Remove(TEntity entity) => Set.Remove(entity);

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) =>
        Db.SaveChangesAsync(cancellationToken);
}
