using AuthServer.Domain.Common;
using AuthServer.Domain.ResourceServers;
using AuthServer.Infrastructure.Persistence.Ef;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Npgsql;

namespace AuthServer.Infrastructure.Persistence;

public class ResourceServerRepository(AuthDbContext db, HybridCache cache) : IResourceServerRepository
{
    private static readonly HybridCacheEntryOptions CacheOptions = new() { Expiration = TimeSpan.FromMinutes(10) };

    // The resource server by id, and the id by audience: one cached resource server per id.
    private static string IdKey(Guid id) => $"resource-server:{id}";
    private static string AudienceKey(string audience) => $"resource-server-audience:{audience}";
    private const string AuthServerKey = "resource-server-auth-server";

    public Task<ResourceServer?> GetByIdAsync(Guid id) =>
        cache.GetOrCreateAsync(IdKey(id), async ct =>
        {
            var entity = await db.ResourceServers.AsNoTracking().SingleOrDefaultAsync(rs => rs.Id == id, ct);
            return entity?.ToDomain();
        }, CacheOptions).AsTask();

    public async Task<ResourceServer> GetAuthServerAsync()
    {
        // Seeded at startup and never deleted, so the id never changes.
        var id = await cache.GetOrCreateAsync(AuthServerKey, async ct =>
            await db.ResourceServers.Where(rs => rs.IsAuthServer).Select(rs => rs.Id).SingleAsync(ct),
            CacheOptions);

        return await GetByIdAsync(id)
            ?? throw new InvalidOperationException("The auth server's resource server was not found.");
    }

    public async Task<List<ResourceServer>> GetByIdsAsync(IReadOnlyCollection<Guid> ids)
    {
        if (ids.Count == 0)
            return [];

        var distinctIds = ids.Distinct().ToList();

        var entities = await db.ResourceServers
            .AsNoTracking()
            .Where(rs => distinctIds.Contains(rs.Id))
            .OrderBy(rs => rs.DisplayName)
            .ToListAsync();

        return entities.Select(e => e.ToDomain()).ToList();
    }

    public Task<PagedList<ResourceServer>> GetPagedListAsync(PagedListQuery query)
    {
        var resourceServers = db.ResourceServers.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(query.SearchTerm))
        {
            var pattern = query.SearchTerm.ToContainsPattern();
            resourceServers = resourceServers.Where(rs => EF.Functions.ILike(rs.Audience, pattern));
        }

        return resourceServers.OrderBy(rs => rs.Audience).ToPagedListAsync(query, e => e.ToDomain());
    }

    public async Task<ResourceServer?> GetByAudienceAsync(string audience) =>
        await GetIdByAudienceAsync(audience) is { } id ? await GetByIdAsync(id) : null;

    public async Task<bool> AudienceExistsAsync(string audience, Guid? excludeId = null) =>
        await GetIdByAudienceAsync(audience) is { } id && id != excludeId;

    public async Task CreateAsync(ResourceServer resourceServer)
    {
        db.ResourceServers.Add(ResourceServerEntity.FromDomain(resourceServer));
        await SaveAsync();

        // A lookup before the create may have cached "not found".
        await cache.RemoveAsync(AudienceKey(resourceServer.Audience));
    }

    public async Task UpdateAsync(ResourceServer resourceServer)
    {
        var entity = await db.ResourceServers.SingleAsync(rs => rs.Id == resourceServer.Id);
        var oldAudience = entity.Audience;

        entity.UpdateFrom(resourceServer);
        await SaveAsync();

        await cache.RemoveAsync([IdKey(resourceServer.Id), AudienceKey(oldAudience), AudienceKey(resourceServer.Audience)]);
    }

    public async Task DeleteAsync(Guid id)
    {
        var audience = await db.ResourceServers.Where(rs => rs.Id == id).Select(rs => rs.Audience).SingleOrDefaultAsync();

        await db.ResourceServers.Where(rs => rs.Id == id).ExecuteDeleteAsync();

        await cache.RemoveAsync(audience is null ? [IdKey(id)] : [IdKey(id), AudienceKey(audience)]);
    }

    private Task<Guid?> GetIdByAudienceAsync(string audience) =>
        cache.GetOrCreateAsync(AudienceKey(audience), async ct =>
            await db.ResourceServers.Where(rs => rs.Audience == audience).Select(rs => (Guid?)rs.Id).SingleOrDefaultAsync(ct),
            CacheOptions).AsTask();

    private async Task SaveAsync()
    {
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: AuthDbContext.ResourceServerAudienceIndex
        })
        {
            // A concurrent request took the audience after the validator checked it.
            db.ChangeTracker.Clear();
            throw new ValidationException(ResourceServer.AudienceTakenError());
        }
    }
}
