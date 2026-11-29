using AuthServer.Domain.Common;
using AuthServer.Domain.Roles;
using AuthServer.Infrastructure.Persistence.Ef;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Npgsql;

namespace AuthServer.Infrastructure.Persistence;

public class RoleRepository(AuthDbContext db, HybridCache cache) : IRoleRepository
{
    private static readonly HybridCacheEntryOptions CacheOptions = new() { Expiration = TimeSpan.FromMinutes(10) };

    // The role by id, and the id by name.
    private static string IdKey(Guid id) => $"role:{id}";
    private static string NameKey(string name) => $"role-name:{name}";

    public Task<Role?> GetByIdAsync(Guid id) =>
        cache.GetOrCreateAsync(IdKey(id), async ct =>
        {
            var entity = await db.Roles.AsNoTracking().SingleOrDefaultAsync(r => r.Id == id, ct);
            return entity?.ToDomain();
        }, CacheOptions).AsTask();

    public async Task<List<Role>> GetByIdsAsync(IReadOnlyCollection<Guid> ids)
    {
        if (ids.Count == 0)
            return [];

        var distinctIds = ids.Distinct().ToList();

        var entities = await db.Roles
            .AsNoTracking()
            .Where(r => distinctIds.Contains(r.Id))
            .OrderBy(r => r.Name)
            .ToListAsync();

        return entities.Select(e => e.ToDomain()).ToList();
    }

    public Task<PagedList<Role>> GetPagedListAsync(RolePagedListQuery query)
    {
        var roles = db.Roles.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(query.SearchTerm))
        {
            var pattern = query.SearchTerm.ToContainsPattern();
            roles = roles.Where(r =>
                EF.Functions.ILike(r.Name, pattern) ||
                EF.Functions.ILike(r.Description, pattern));
        }

        if (query.ResourceServerId is { } resourceServerId)
            roles = roles.Where(r => r.ResourceServerId == resourceServerId);

        return roles.OrderBy(r => r.Name).ToPagedListAsync(query, e => e.ToDomain());
    }

    public async Task<Dictionary<string, Guid>> GetTenantRoleIdsByRoleNamesAsync(IReadOnlyCollection<string> names)
    {
        if (names.Count == 0)
            return [];

        return await db.Roles
            .Where(r => names.Contains(r.Name) && !r.ResourceServer.IsAuthServer)
            .ToDictionaryAsync(r => r.Name, r => r.Id);
    }

    public async Task<bool> NameExistsAsync(string name, Guid? excludeId = null)
    {
        var id = await cache.GetOrCreateAsync(NameKey(name), async ct =>
            await db.Roles.Where(r => r.Name == name).Select(r => (Guid?)r.Id).SingleOrDefaultAsync(ct),
            CacheOptions);

        return id is { } roleId && roleId != excludeId;
    }

    public Task<bool> AnyForResourceServerAsync(Guid resourceServerId) =>
        db.Roles.AnyAsync(r => r.ResourceServerId == resourceServerId);

    public async Task CreateAsync(Role role)
    {
        db.Roles.Add(RoleEntity.FromDomain(role));
        await SaveAsync();

        // A lookup before the create may have cached "not found".
        await cache.RemoveAsync(NameKey(role.Name));
    }

    public async Task UpdateAsync(Role role)
    {
        var entity = await db.Roles.SingleAsync(r => r.Id == role.Id);
        var oldName = entity.Name;

        entity.UpdateFrom(role);
        await SaveAsync();

        await cache.RemoveAsync([IdKey(role.Id), NameKey(oldName), NameKey(role.Name)]);
    }

    public async Task DeleteAsync(Guid id)
    {
        var name = await db.Roles.Where(r => r.Id == id).Select(r => r.Name).SingleOrDefaultAsync();

        await db.Roles.Where(r => r.Id == id).ExecuteDeleteAsync();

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
            ConstraintName: AuthDbContext.RoleNameIndex
        })
        {
            // A concurrent request took the name after the validator checked it.
            db.ChangeTracker.Clear();
            throw new ValidationException(Role.NameTakenError());
        }
    }
}
