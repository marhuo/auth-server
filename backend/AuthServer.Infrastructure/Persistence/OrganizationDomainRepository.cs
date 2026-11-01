using AuthServer.Domain.Common;
using AuthServer.Domain.Organizations;
using AuthServer.Infrastructure.Persistence.Ef;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Npgsql;

namespace AuthServer.Infrastructure.Persistence;

public class OrganizationDomainRepository(AuthDbContext db, HybridCache cache) : IOrganizationDomainRepository
{
    private static readonly HybridCacheEntryOptions CacheOptions = new() { Expiration = TimeSpan.FromMinutes(5) };

    // The domain by id, and the organization's domains. Internal: OrganizationRepository deletes an organization's domains.
    internal static string IdKey(Guid id) => $"organization-domain:{id}";
    internal static string OrganizationKey(Guid organizationId) => $"organization-domains:{organizationId}";

    public async Task<OrganizationDomain?> GetByIdAsync(Guid id)
    {
        var domains = await cache.GetOrLoadAsync([id], IdKey, d => d.Id, async missing =>
        {
            var entities = await db.OrganizationDomains.AsNoTracking().Where(d => missing.Contains(d.Id)).ToListAsync();
            return entities.Select(e => e.ToDomain()).ToList();
        }, CacheOptions);

        return domains.SingleOrDefault();
    }

    public Task<List<OrganizationDomain>> GetByOrganizationIdAsync(Guid organizationId) =>
        cache.GetOrCreateAsync(OrganizationKey(organizationId), async ct =>
        {
            var entities = await db.OrganizationDomains
                .AsNoTracking()
                .Where(d => d.OrganizationId == organizationId)
                .OrderBy(d => d.Name)
                .ToListAsync(ct);

            return entities.Select(e => e.ToDomain()).ToList();
        }, CacheOptions).AsTask();

    public async Task<List<OrganizationDomain>> GetVerifiedBatchAsync(Guid? afterId, int batchSize)
    {
        var entities = await db.OrganizationDomains
            .AsNoTracking()
            .Where(d => d.VerifiedAt != null && (afterId == null || d.Id > afterId))
            .OrderBy(d => d.Id)
            .Take(batchSize)
            .ToListAsync();

        return entities.Select(e => e.ToDomain()).ToList();
    }

    public Task<bool> NameExistsInOrganizationAsync(Guid organizationId, string name) =>
        db.OrganizationDomains.AnyAsync(d => d.OrganizationId == organizationId && d.Name == name);

    public Task<bool> VerifiedByOtherOrganizationAsync(string name, Guid organizationId) =>
        db.OrganizationDomains.AnyAsync(d => d.Name == name && d.VerifiedAt != null && d.OrganizationId != organizationId);

    public async Task CreateAsync(OrganizationDomain domain)
    {
        db.OrganizationDomains.Add(OrganizationDomainEntity.FromDomain(domain));
        await db.SaveChangesAsync();

        await cache.RemoveAsync(OrganizationKey(domain.OrganizationId));
    }

    public async Task DeleteAsync(Guid id)
    {
        var organizationId = await db.OrganizationDomains.Where(d => d.Id == id).Select(d => (Guid?)d.OrganizationId).SingleOrDefaultAsync();

        await db.OrganizationDomains.Where(d => d.Id == id).ExecuteDeleteAsync();

        await cache.RemoveAsync(organizationId is { } t ? [IdKey(id), OrganizationKey(t)] : [IdKey(id)]);
    }

    public async Task UpdateAsync(OrganizationDomain domain)
    {
        var entity = await db.OrganizationDomains.SingleAsync(d => d.Id == domain.Id);
        entity.UpdateFrom(domain);

        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: AuthDbContext.OrganizationDomainVerifiedNameIndex
        })
        {
            // Another organization verified the domain after the validator checked it.
            db.ChangeTracker.Clear();
            throw new ValidationException(OrganizationDomain.VerifiedByOtherOrganizationError());
        }

        await cache.RemoveAsync([IdKey(domain.Id), OrganizationKey(domain.OrganizationId)]);
    }
}
