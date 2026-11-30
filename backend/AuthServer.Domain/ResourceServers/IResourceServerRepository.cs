namespace AuthServer.Domain.ResourceServers;

public interface IResourceServerRepository
{
    Task<ResourceServer?> GetByIdAsync(Guid id);

    // The auth server's own resource server. Always exists (seeded at startup).
    Task<ResourceServer> GetAuthServerAsync();

    // Ordered by display name.
    Task<List<ResourceServer>> GetByIdsAsync(IReadOnlyCollection<Guid> ids);

    // Ordered by audience. SearchTerm matches the audience.
    Task<KeysetPagedList<ResourceServer>> GetPagedListAsync(KeysetPagedListQuery query);

    Task<ResourceServer?> GetByAudienceAsync(string audience);

    Task<bool> AudienceExistsAsync(string audience, Guid? excludeId = null);

    Task CreateAsync(ResourceServer resourceServer);

    Task UpdateAsync(ResourceServer resourceServer);

    Task DeleteAsync(Guid id);
}
