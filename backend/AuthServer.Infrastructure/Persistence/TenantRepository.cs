using AuthServer.Domain.Common;
using AuthServer.Domain.Tenants;
using AuthServer.Infrastructure.Persistence.Ef;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Npgsql;

namespace AuthServer.Infrastructure.Persistence;

public class TenantRepository(AuthDbContext db, HybridCache cache) : ITenantRepository
{
    private static readonly HybridCacheEntryOptions CacheOptions = new() { Expiration = TimeSpan.FromMinutes(5) };

    private static string IdKey(Guid id) => $"tenant:{id}";

    public async Task<Tenant?> GetByIdAsync(Guid id) =>
        (await GetByIdsAsync([id])).SingleOrDefault();

    public async Task<List<Tenant>> GetByIdsAsync(IReadOnlyCollection<Guid> ids)
    {
        if (ids.Count == 0)
            return [];

        var tenants = await cache.GetOrLoadAsync(ids, IdKey, t => t.Id, async missing =>
        {
            var entities = await db.Tenants.AsNoTracking().Where(t => missing.Contains(t.Id)).ToListAsync();
            return entities.Select(e => e.ToDomain()).ToList();
        }, CacheOptions);

        // Sorted in memory: some come from the cache.
        return tenants.OrderBy(t => t.NormalizedName).ToList();
    }

    public Task<PagedList<Tenant>> GetPagedListAsync(PagedListQuery query)
    {
        var tenants = db.Tenants.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(query.SearchTerm))
        {
            var pattern = Tenant.NormalizeName(query.SearchTerm).ToContainsPattern();
            tenants = tenants.Where(t => EF.Functions.Like(t.NormalizedName, pattern));
        }

        return tenants.OrderBy(t => t.NormalizedName).ToPagedListAsync(query, e => e.ToDomain());
    }

    public Task<bool> SlugExistsAsync(string slug, Guid? excludeId = null) =>
        db.Tenants.AnyAsync(t => t.Slug == slug && t.Id != excludeId);

    public async Task CreateAsync(Tenant tenant)
    {
        db.Tenants.Add(TenantEntity.FromDomain(tenant));
        await SaveAsync();
    }

    public async Task UpdateAsync(Tenant tenant)
    {
        var entity = await db.Tenants.SingleAsync(t => t.Id == tenant.Id);
        entity.UpdateFrom(tenant);
        await SaveAsync();

        await cache.RemoveAsync(IdKey(tenant.Id));
    }

    public async Task DeleteAsync(Guid id)
    {
        // Read first, to remove them from the cache: the users whose roles change, and the domains.
        var users = await db.UserRoles
            .Where(ur => ur.TenantId == id)
            .Select(ur => new { ur.UserId, ur.User.NormalizedEmail })
            .Distinct()
            .ToListAsync();
        var domainIds = await db.TenantDomains.Where(d => d.TenantId == id).Select(d => d.Id).ToListAsync();

        await using var transaction = await db.Database.BeginTransactionAsync();

        // Rows that point to the tenant first: all foreign keys are Restrict.
        await db.UserRoles.Where(ur => ur.TenantId == id).ExecuteDeleteAsync();
        await db.TenantDomains.Where(d => d.TenantId == id).ExecuteDeleteAsync();
        await db.Tenants.Where(t => t.Id == id).ExecuteDeleteAsync();

        await transaction.CommitAsync();

        await cache.RemoveAsync([
            IdKey(id),
            TenantDomainRepository.TenantKey(id),
            .. domainIds.Select(TenantDomainRepository.IdKey),
            .. users.Select(u => UserRepository.IdKey(u.UserId)),
            .. users.Select(u => UserRepository.EmailKey(u.NormalizedEmail))]);
    }

    // A tenant that nothing points to: no user roles, clients or domains.
    public async Task<int> DeleteUnusedAsync(DateTimeOffset createdBefore)
    {
        var unused = db.Tenants.Where(t => t.FirstSignInAt == null
            && t.CreatedAt < createdBefore
            && !t.UserRoles.Any()
            && !t.Clients.Any()
            && !db.TenantDomains.Any(d => d.TenantId == t.Id));

        // The ids are read first, so that the deleted tenants can be removed from the cache. The delete
        // checks the conditions again: a tenant may have been taken into use in between.
        var ids = await unused.Select(t => t.Id).ToListAsync();
        if (ids.Count == 0)
            return 0;

        var deletedCount = await unused.Where(t => ids.Contains(t.Id)).ExecuteDeleteAsync();

        await cache.RemoveAsync(ids.Select(IdKey));
        return deletedCount;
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
            ConstraintName: AuthDbContext.TenantSlugIndex
        })
        {
            // A concurrent request took the slug after the validator checked it.
            db.ChangeTracker.Clear();
            throw new ValidationException(Tenant.SlugTakenError());
        }
    }
}
