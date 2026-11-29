using AuthServer.Domain.Common;
using AuthServer.Domain.Tenants;
using AuthServer.Infrastructure.Persistence.Ef;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Npgsql;

namespace AuthServer.Infrastructure.Persistence;

public class TenantDomainRepository(AuthDbContext db, HybridCache cache) : ITenantDomainRepository
{
    private static readonly HybridCacheEntryOptions CacheOptions = new() { Expiration = TimeSpan.FromMinutes(5) };

    // The domain by id, and the tenant's domains. Internal: TenantRepository deletes a tenant's domains.
    internal static string IdKey(Guid id) => $"tenant-domain:{id}";
    internal static string TenantKey(Guid tenantId) => $"tenant-domains:{tenantId}";

    public async Task<TenantDomain?> GetByIdAsync(Guid id)
    {
        var domains = await cache.GetOrLoadAsync([id], IdKey, d => d.Id, async missing =>
        {
            var entities = await db.TenantDomains.AsNoTracking().Where(d => missing.Contains(d.Id)).ToListAsync();
            return entities.Select(e => e.ToDomain()).ToList();
        }, CacheOptions);

        return domains.SingleOrDefault();
    }

    public Task<List<TenantDomain>> GetByTenantIdAsync(Guid tenantId) =>
        cache.GetOrCreateAsync(TenantKey(tenantId), async ct =>
        {
            var entities = await db.TenantDomains
                .AsNoTracking()
                .Where(d => d.TenantId == tenantId)
                .OrderBy(d => d.Name)
                .ToListAsync(ct);

            return entities.Select(e => e.ToDomain()).ToList();
        }, CacheOptions).AsTask();

    public async Task<List<TenantDomain>> GetVerifiedBatchAsync(Guid? afterId, int batchSize)
    {
        var entities = await db.TenantDomains
            .AsNoTracking()
            .Where(d => d.VerifiedAt != null && (afterId == null || d.Id > afterId))
            .OrderBy(d => d.Id)
            .Take(batchSize)
            .ToListAsync();

        return entities.Select(e => e.ToDomain()).ToList();
    }

    public Task<bool> NameExistsInTenantAsync(Guid tenantId, string name) =>
        db.TenantDomains.AnyAsync(d => d.TenantId == tenantId && d.Name == name);

    public Task<bool> VerifiedByOtherTenantAsync(string name, Guid tenantId) =>
        db.TenantDomains.AnyAsync(d => d.Name == name && d.VerifiedAt != null && d.TenantId != tenantId);

    public async Task CreateAsync(TenantDomain domain)
    {
        db.TenantDomains.Add(TenantDomainEntity.FromDomain(domain));
        await db.SaveChangesAsync();

        await cache.RemoveAsync(TenantKey(domain.TenantId));
    }

    public async Task DeleteAsync(Guid id)
    {
        var tenantId = await db.TenantDomains.Where(d => d.Id == id).Select(d => (Guid?)d.TenantId).SingleOrDefaultAsync();

        await db.TenantDomains.Where(d => d.Id == id).ExecuteDeleteAsync();

        await cache.RemoveAsync(tenantId is { } t ? [IdKey(id), TenantKey(t)] : [IdKey(id)]);
    }

    public async Task UpdateAsync(TenantDomain domain)
    {
        var entity = await db.TenantDomains.SingleAsync(d => d.Id == domain.Id);
        entity.UpdateFrom(domain);

        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: AuthDbContext.TenantDomainVerifiedNameIndex
        })
        {
            // Another tenant verified the domain after the validator checked it.
            db.ChangeTracker.Clear();
            throw new ValidationException(TenantDomain.VerifiedByOtherTenantError());
        }

        await cache.RemoveAsync([IdKey(domain.Id), TenantKey(domain.TenantId)]);
    }
}
