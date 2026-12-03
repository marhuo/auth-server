using AuthServer.Domain.Clients;
using AuthServer.Domain.Common;
using AuthServer.Infrastructure.Persistence.Ef;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Npgsql;

namespace AuthServer.Infrastructure.Persistence;

public class ClientRepository(AuthDbContext db, HybridCache cache) : IClientRepository
{
    private static readonly HybridCacheEntryOptions CacheOptions = new() { Expiration = TimeSpan.FromMinutes(5) };

    private IQueryable<ClientEntity> ReadQuery => db.Clients.AsNoTracking().Include(c => c.Scopes);

    // The client by id, and the id by client id: one cached client per id.
    private static string IdKey(Guid id) => $"client:{id}";
    private static string ClientIdKey(string clientId) => $"client-id:{clientId}";

    public async Task<Client?> GetByIdAsync(Guid id) =>
        (await GetByIdsAsync([id])).SingleOrDefault();

    public async Task<Client?> GetByClientIdAsync(string clientId)
    {
        var id = await cache.GetOrCreateAsync(ClientIdKey(clientId), async ct =>
            await db.Clients.Where(c => c.ClientId == clientId).Select(c => (Guid?)c.Id).SingleOrDefaultAsync(ct),
            CacheOptions);

        return id is { } clientGuid ? await GetByIdAsync(clientGuid) : null;
    }

    public async Task<Client?> FindActiveByClientIdAsync(string clientId)
    {
        var client = await GetByClientIdAsync(clientId);
        return client is { IsActive: true } ? client : null;
    }

    public async Task<List<Client>> GetByIdsAsync(IReadOnlyCollection<Guid> ids)
    {
        if (ids.Count == 0)
            return [];

        var clients = await cache.GetOrLoadAsync(ids, IdKey, c => c.Id, async missing =>
        {
            var entities = await ReadQuery.Where(c => missing.Contains(c.Id)).ToListAsync();
            return entities.Select(e => e.ToDomain()).ToList();
        }, CacheOptions);

        // Sorted in memory: some come from the cache.
        return clients.OrderBy(c => c.ClientId).ToList();
    }

    public Task<KeysetPagedList<Client>> GetPagedListAsync(KeysetPagedListQuery query)
    {
        var clients = ReadQuery;

        if (!string.IsNullOrWhiteSpace(query.SearchTerm))
        {
            var pattern = query.SearchTerm.ToContainsPattern();
            clients = clients.Where(c =>
                EF.Functions.ILike(c.ClientId, pattern) ||
                EF.Functions.ILike(c.DisplayName, pattern));
        }

        return clients.ToKeysetPagedListAsync(query, c => c.ClientId, e => e.ToDomain());
    }

    public Task<bool> ClientIdExistsAsync(string clientId, Guid? excludeId = null) =>
        db.Clients.AnyAsync(c => c.ClientId == clientId && c.Id != excludeId);

    public Task<bool> AnyForTargetResourceServerAsync(Guid resourceServerId) =>
        db.Clients.AnyAsync(c => c.TargetResourceServerId == resourceServerId);

    public Task<bool> AnyForOrganizationAsync(Guid organizationId) =>
        db.Clients.AnyAsync(c => c.OrganizationId == organizationId);

    public async Task CreateAsync(Client client)
    {
        var entity = ClientEntity.FromDomain(client);
        await SyncScopesAsync(entity, client.ScopeIds);

        db.Clients.Add(entity);
        await SaveAsync();

        // A lookup before the create may have cached "not found".
        await cache.RemoveAsync(ClientIdKey(client.ClientId));
    }

    public async Task UpdateAsync(Client client)
    {
        var entity = await db.Clients.Include(c => c.Scopes).SingleAsync(c => c.Id == client.Id);
        var oldClientId = entity.ClientId;

        entity.UpdateFrom(client);
        await SyncScopesAsync(entity, client.ScopeIds);

        await SaveAsync();

        await cache.RemoveAsync([IdKey(client.Id), ClientIdKey(oldClientId), ClientIdKey(client.ClientId)]);
    }

    // Also deletes the client's tokens and codes, so its access ends at once.
    public async Task DeleteAsync(Guid id)
    {
        await using var transaction = await db.Database.BeginTransactionAsync();

        await db.RefreshTokens.Where(t => t.ClientId == id).ExecuteDeleteAsync();
        await db.AuthorizationCodes.Where(c => c.ClientId == id).ExecuteDeleteAsync();

        // Through the tracked entity, so EF also deletes the rows of the client-scope join table.
        var entity = await db.Clients.Include(c => c.Scopes).SingleAsync(c => c.Id == id);
        entity.Scopes.Clear();
        db.Clients.Remove(entity);
        await db.SaveChangesAsync();

        await transaction.CommitAsync();

        await cache.RemoveAsync([IdKey(id), ClientIdKey(entity.ClientId)]);
    }

    private async Task SyncScopesAsync(ClientEntity entity, IReadOnlyList<Guid> scopeIds)
    {
        entity.Scopes.RemoveAll(s => !scopeIds.Contains(s.Id));

        var missing = scopeIds.Where(id => entity.Scopes.All(s => s.Id != id)).ToList();
        if (missing.Count == 0)
            return;

        var added = await db.Scopes.Where(s => missing.Contains(s.Id)).ToListAsync();
        entity.Scopes.AddRange(added);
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
            ConstraintName: AuthDbContext.ClientIdIndex
        })
        {
            // A concurrent request took the client id after the validator checked it.
            db.ChangeTracker.Clear();
            throw new ValidationException(Client.ClientIdTakenError());
        }
    }
}
