using AuthServer.Domain.Common;
using AuthServer.Domain.Scopes;
using AuthServer.Infrastructure.Persistence.Ef;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Npgsql;

namespace AuthServer.Infrastructure.Persistence;

public class ScopeRepository(AuthDbContext db, HybridCache cache) : IScopeRepository
{
    private static readonly HybridCacheEntryOptions CacheOptions = new() { Expiration = TimeSpan.FromMinutes(10) };

    // The scope by id and by name.
    private static string IdKey(Guid id) => $"scope:{id}";
    private static string NameKey(string name) => $"scope-name:{name}";

    public async Task<Scope?> GetByIdAsync(Guid id) =>
        (await GetByIdsAsync([id])).SingleOrDefault();

    public async Task<List<Scope>> GetByIdsAsync(IReadOnlyCollection<Guid> ids)
    {
        if (ids.Count == 0)
            return [];

        var scopes = await cache.GetOrLoadAsync(ids, IdKey, s => s.Id, async missing =>
        {
            var entities = await db.Scopes.AsNoTracking().Where(s => missing.Contains(s.Id)).ToListAsync();
            return entities.Select(e => e.ToDomain()).ToList();
        }, CacheOptions);

        // Sorted in memory: some come from the cache.
        return scopes.OrderBy(s => s.Name).ToList();
    }

    public Task<KeysetPagedList<Scope>> GetPagedListAsync(ScopePagedListQuery query)
    {
        var scopes = db.Scopes.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(query.SearchTerm))
        {
            var pattern = query.SearchTerm.ToContainsPattern();
            scopes = scopes.Where(s =>
                EF.Functions.ILike(s.Name, pattern) ||
                EF.Functions.ILike(s.DisplayName, pattern));
        }

        if (query.ResourceServerId is { } resourceServerId)
            scopes = scopes.Where(s => s.ResourceServerId == resourceServerId);

        return scopes.ToKeysetPagedListAsync(query, s => s.Name, e => e.ToDomain());
    }

    public async Task<List<Scope>> GetByResourceServerIdAsync(Guid resourceServerId)
    {
        var entities = await db.Scopes
            .AsNoTracking()
            .Where(s => s.ResourceServerId == resourceServerId)
            .OrderBy(s => s.Name)
            .ToListAsync();

        return entities.Select(e => e.ToDomain()).ToList();
    }

    public async Task<List<Scope>> GetGlobalAsync()
    {
        var entities = await db.Scopes
            .AsNoTracking()
            .Where(s => s.ResourceServerId == null)
            .OrderBy(s => s.Name)
            .ToListAsync();

        return entities.Select(e => e.ToDomain()).ToList();
    }

    public async Task<List<Scope>> GetByNamesAsync(IReadOnlyCollection<string> names)
    {
        if (names.Count == 0)
            return [];

        var scopes = await cache.GetOrLoadAsync(names, NameKey, s => s.Name, async missing =>
        {
            var entities = await db.Scopes.AsNoTracking().Where(s => missing.Contains(s.Name)).ToListAsync();
            return entities.Select(e => e.ToDomain()).ToList();
        }, CacheOptions);

        // Sorted in memory: some come from the cache.
        return scopes.OrderBy(s => s.Name).ToList();
    }

    public async Task<bool> NameExistsAsync(string name, Guid? excludeId = null) =>
        (await GetByNamesAsync([name])).Any(s => s.Id != excludeId);

    public Task<bool> IsAssignedToClientsAsync(Guid scopeId) =>
        db.Scopes.Where(s => s.Id == scopeId).SelectMany(s => s.Clients).AnyAsync();

    public Task<bool> AnyForResourceServerAsync(Guid resourceServerId) =>
        db.Scopes.AnyAsync(s => s.ResourceServerId == resourceServerId);

    public async Task CreateAsync(Scope scope)
    {
        db.Scopes.Add(ScopeEntity.FromDomain(scope));
        await SaveAsync();
    }

    public async Task UpdateAsync(Scope scope)
    {
        var entity = await db.Scopes.SingleAsync(s => s.Id == scope.Id);
        var oldName = entity.Name;

        entity.UpdateFrom(scope);
        await SaveAsync();

        await cache.RemoveAsync([IdKey(scope.Id), NameKey(oldName), NameKey(scope.Name)]);
    }

    public async Task DeleteAsync(Guid id)
    {
        var name = await db.Scopes.Where(s => s.Id == id).Select(s => s.Name).SingleOrDefaultAsync();

        await db.Scopes.Where(s => s.Id == id).ExecuteDeleteAsync();

        await cache.RemoveAsync(name is null ? [IdKey(id)] : [IdKey(id), NameKey(name)]);
    }

    private async Task SaveAsync()
    {
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: AuthDbContext.ScopeNameIndex
        })
        {
            // A concurrent request took the name after the validator checked it.
            db.ChangeTracker.Clear();
            throw new ValidationException(Scope.NameTakenError());
        }
    }
}
