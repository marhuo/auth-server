using AuthServer.Domain.Common;
using AuthServer.Domain.Organizations;
using AuthServer.Infrastructure.Persistence.Ef;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Npgsql;

namespace AuthServer.Infrastructure.Persistence;

public class OrganizationRepository(AuthDbContext db, HybridCache cache) : IOrganizationRepository
{
    private static readonly HybridCacheEntryOptions CacheOptions = new() { Expiration = TimeSpan.FromMinutes(5) };

    private static string IdKey(Guid id) => $"organization:{id}";

    public async Task<Organization?> GetByIdAsync(Guid id) =>
        (await GetByIdsAsync([id])).SingleOrDefault();

    public async Task<List<Organization>> GetByIdsAsync(IReadOnlyCollection<Guid> ids)
    {
        if (ids.Count == 0)
            return [];

        var organizations = await cache.GetOrLoadAsync(ids, IdKey, t => t.Id, async missing =>
        {
            var entities = await db.Organizations.AsNoTracking().Where(t => missing.Contains(t.Id)).ToListAsync();
            return entities.Select(e => e.ToDomain()).ToList();
        }, CacheOptions);

        // Sorted in memory: some come from the cache.
        return organizations.OrderBy(t => t.NormalizedName).ToList();
    }

    public Task<KeysetPagedList<Organization>> GetPagedListAsync(KeysetPagedListQuery query)
    {
        var organizations = db.Organizations.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(query.SearchTerm))
        {
            var pattern = Organization.NormalizeName(query.SearchTerm).ToContainsPattern();
            organizations = organizations.Where(t => EF.Functions.Like(t.NormalizedName, pattern));
        }

        return organizations.ToKeysetPagedListAsync(query, t => t.Slug, e => e.ToDomain());
    }

    public Task<bool> SlugExistsAsync(string slug, Guid? excludeId = null) =>
        db.Organizations.AnyAsync(t => t.Slug == slug && t.Id != excludeId);

    public async Task CreateAsync(Organization organization)
    {
        db.Organizations.Add(OrganizationEntity.FromDomain(organization));
        await SaveAsync();
    }

    public async Task UpdateAsync(Organization organization)
    {
        var entity = await db.Organizations.SingleAsync(t => t.Id == organization.Id);
        entity.UpdateFrom(organization);
        await SaveAsync();

        await cache.RemoveAsync(IdKey(organization.Id));
    }

    public async Task DeleteAsync(Guid id)
    {
        // Read first, to remove them from the cache: the users whose roles change, and the domains.
        var users = await db.UserRoles
            .Where(ur => ur.OrganizationId == id)
            .Select(ur => new { ur.UserId, ur.User.NormalizedEmail })
            .Distinct()
            .ToListAsync();
        var domainIds = await db.OrganizationDomains.Where(d => d.OrganizationId == id).Select(d => d.Id).ToListAsync();

        await using var transaction = await db.Database.BeginTransactionAsync();

        // Rows that point to the organization first: all foreign keys are Restrict.
        await db.UserRoles.Where(ur => ur.OrganizationId == id).ExecuteDeleteAsync();
        await db.OrganizationDomains.Where(d => d.OrganizationId == id).ExecuteDeleteAsync();
        await db.Organizations.Where(t => t.Id == id).ExecuteDeleteAsync();

        await transaction.CommitAsync();

        await cache.RemoveAsync([
            IdKey(id),
            OrganizationDomainRepository.OrganizationKey(id),
            .. domainIds.Select(OrganizationDomainRepository.IdKey),
            .. users.Select(u => UserRepository.IdKey(u.UserId)),
            .. users.Select(u => UserRepository.EmailKey(u.NormalizedEmail))]);
    }

    // An organization that nothing points to: no user roles, clients or domains.
    public async Task<int> DeleteUnusedAsync(DateTimeOffset createdBefore)
    {
        var unused = db.Organizations.Where(t => t.FirstSignInAt == null
            && t.CreatedAt < createdBefore
            && !t.UserRoles.Any()
            && !t.Clients.Any()
            && !db.OrganizationDomains.Any(d => d.OrganizationId == t.Id));

        // The ids are read first, so that the deleted organizations can be removed from the cache. The delete
        // checks the conditions again: an organization may have been taken into use in between.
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
            ConstraintName: AuthDbContext.OrganizationSlugIndex
        })
        {
            // A concurrent request took the slug after the validator checked it.
            db.ChangeTracker.Clear();
            throw new ValidationException(Organization.SlugTakenError());
        }
    }
}
