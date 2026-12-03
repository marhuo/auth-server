using AuthServer.Domain.Common;
using AuthServer.Domain.Users;
using AuthServer.Infrastructure.Persistence.Ef;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Npgsql;

namespace AuthServer.Infrastructure.Persistence;

public class UserRepository(AuthDbContext db, HybridCache cache) : IUserRepository
{
    // Short: the lock and the roles affect sign-in.
    private static readonly HybridCacheEntryOptions CacheOptions = new() { Expiration = TimeSpan.FromMinutes(1) };

    // Split query: roles and external ids in their own queries, so their rows are not multiplied.
    private IQueryable<UserEntity> ReadQuery =>
        db.Users.AsNoTracking().Include(u => u.UserRoles).Include(u => u.ExternalIds).AsSplitQuery();

    // The user by id and by normalized email. Internal: OrganizationRepository removes users whose roles it
    // deletes.
    internal static string IdKey(Guid id) => $"user:{id}";
    internal static string EmailKey(string normalizedEmail) => $"user-email:{normalizedEmail}";

    public async Task<User?> GetByExternalIdAsync(string provider, string providerUserId)
    {
        var entity = await ReadQuery.SingleOrDefaultAsync(u =>
            u.ExternalIds.Any(x => x.Provider == provider && x.ProviderUserId == providerUserId));
        return entity?.ToDomain();
    }

    public async Task<User?> GetByIdAsync(Guid id) =>
        (await GetByIdsAsync([id])).SingleOrDefault();

    public async Task<User?> GetByNormalizedEmailAsync(string normalizedEmail)
    {
        var users = await cache.GetOrLoadAsync([normalizedEmail], EmailKey, u => u.NormalizedEmail, async missing =>
        {
            var entities = await ReadQuery.Where(u => missing.Contains(u.NormalizedEmail)).ToListAsync();
            return entities.Select(e => e.ToDomain()).ToList();
        }, CacheOptions);

        return users.SingleOrDefault();
    }

    public async Task<List<User>> GetByIdsAsync(IReadOnlyCollection<Guid> ids)
    {
        if (ids.Count == 0)
            return [];

        var users = await cache.GetOrLoadAsync(ids, IdKey, u => u.Id, async missing =>
        {
            var entities = await ReadQuery.Where(u => missing.Contains(u.Id)).ToListAsync();
            return entities.Select(e => e.ToDomain()).ToList();
        }, CacheOptions);

        // Sorted in memory: some come from the cache.
        return users.OrderBy(u => u.NormalizedEmail).ToList();
    }

    public Task<KeysetPagedList<User>> GetPagedListAsync(UserPagedListQuery query)
    {
        var users = ReadQuery;

        if (!string.IsNullOrWhiteSpace(query.SearchTerm))
        {
            var pattern = query.SearchTerm.ToContainsPattern();

            // Matches the email or a role name. Two separate queries joined with Union, so that each
            // can use its own index (ix_users_normalized_email_trgm; ix_roles_name_trgm and
            // ix_user_roles_role_id). One OR across the tables would make PostgreSQL read every user.
            var roleIds = db.Roles.Where(r => EF.Functions.ILike(r.Name, pattern)).Select(r => r.Id);
            var byEmail = db.Users.Where(u => EF.Functions.ILike(u.NormalizedEmail, pattern)).Select(u => u.Id);
            var byRole = db.UserRoles.Where(ur => roleIds.Contains(ur.RoleId)).Select(ur => ur.UserId);
            var matchingIds = byEmail.Union(byRole);

            users = users.Where(u => matchingIds.Contains(u.Id));
        }

        if (query.OrganizationId is { } organizationId)
        {
            users = users.Where(u => u.UserRoles.Any(ur => ur.OrganizationId == organizationId));
        }

        return users.ToKeysetPagedListAsync(query, u => u.NormalizedEmail, e => e.ToDomain());
    }

    public Task<bool> IsRoleAssignedToAnyAsync(Guid roleId) =>
        db.UserRoles.AnyAsync(ur => ur.RoleId == roleId);

    public Task<bool> HasOtherActiveHolderAsync(Guid roleId, Guid userId) =>
        db.UserRoles.AnyAsync(ur =>
            ur.RoleId == roleId
            && ur.UserId != userId
            && !ur.User.Locked);

    public async Task<int> DeleteUnusedInvitedAsync(DateTimeOffset createdBefore)
    {
        var unused = db.Users.Where(u => u.Status == UserStatuses.Invited
            && u.CreatedAt < createdBefore
            && !u.UserRoles.Any());

        // Read first, so that the deleted users can be removed from the cache. The last delete checks
        // the conditions again: a user may have been given a role in between.
        var users = await unused.Select(u => new { u.Id, u.NormalizedEmail }).ToListAsync();
        if (users.Count == 0)
            return 0;

        var userIds = users.Select(u => u.Id).ToList();

        await using var transaction = await db.Database.BeginTransactionAsync();

        // The rows that point to the users first: all foreign keys are Restrict.
        await db.RefreshTokens.Where(t => userIds.Contains(t.UserId)).ExecuteDeleteAsync();
        await db.AuthorizationCodes.Where(c => userIds.Contains(c.UserId)).ExecuteDeleteAsync();
        await db.UserExternalIds.Where(x => userIds.Contains(x.UserId)).ExecuteDeleteAsync();
        var deletedCount = await unused.Where(u => userIds.Contains(u.Id)).ExecuteDeleteAsync();

        await transaction.CommitAsync();

        await cache.RemoveAsync(users.SelectMany(u => new[] { IdKey(u.Id), EmailKey(u.NormalizedEmail) }));
        return deletedCount;
    }

    public async Task CreateAsync(User user)
    {
        var entity = UserEntity.FromDomain(user);
        SyncRoles(entity, user);
        AddNewExternalIds(entity, user);

        db.Users.Add(entity);
        await SaveAsync();
    }

    public async Task UpdateAsync(User user)
    {
        var entity = await db.Users
            .Include(u => u.UserRoles)
            .Include(u => u.ExternalIds)
            .AsSplitQuery()
            .SingleAsync(u => u.Id == user.Id);
        var oldEmail = entity.NormalizedEmail;

        entity.UpdateFrom(user);
        SyncRoles(entity, user);
        AddNewExternalIds(entity, user);

        await SaveAsync();

        await cache.RemoveAsync([IdKey(user.Id), EmailKey(oldEmail), EmailKey(user.NormalizedEmail)]);
    }

    private void SyncRoles(UserEntity entity, User user)
    {
        // Removed explicitly: all foreign keys use DeleteBehavior.Restrict, so EF does not delete orphans.
        foreach (var removed in entity.UserRoles.Where(ur => !user.HasRole(ur.RoleId, ur.OrganizationId)).ToList())
        {
            entity.UserRoles.Remove(removed);
            db.UserRoles.Remove(removed);
        }

        // Added explicitly: the key is set here (Guid.CreateVersion7), and EF treats a new entity with
        // a set generated key found only through a navigation as existing, which would turn the
        // insert into an UPDATE of a missing row (DbUpdateConcurrencyException).
        foreach (var role in user.Roles.Where(r => !entity.UserRoles.Any(ur => ur.RoleId == r.RoleId && ur.OrganizationId == r.OrganizationId)).ToList())
        {
            var added = new UserRoleEntity
            {
                Id = Guid.CreateVersion7(),
                UserId = entity.Id,
                RoleId = role.RoleId,
                OrganizationId = role.OrganizationId,
                CreatedAt = role.CreatedAt
            };

            entity.UserRoles.Add(added);
            db.UserRoles.Add(added);
        }
    }

    // External ids are only added; the domain has no way to remove them. Added explicitly, as in SyncRoles.
    private void AddNewExternalIds(UserEntity entity, User user)
    {
        foreach (var externalId in user.ExternalIds.Where(x =>
            !entity.ExternalIds.Any(e => e.Provider == x.Provider && e.ProviderUserId == x.ProviderUserId)))
        {
            var added = new UserExternalIdEntity
            {
                Id = Guid.CreateVersion7(),
                UserId = entity.Id,
                Provider = externalId.Provider,
                ProviderUserId = externalId.ProviderUserId,
                CreatedAt = externalId.CreatedAt
            };

            entity.ExternalIds.Add(added);
            db.UserExternalIds.Add(added);
        }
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
            ConstraintName: AuthDbContext.UserNormalizedEmailIndex
        })
        {
            // A concurrent request took the email after the validator checked it.
            db.ChangeTracker.Clear();
            throw new ValidationException(User.EmailTakenError());
        }
    }
}
