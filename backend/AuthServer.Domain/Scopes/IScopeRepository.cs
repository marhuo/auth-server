namespace AuthServer.Domain.Scopes;

public interface IScopeRepository
{
    Task<Scope?> GetByIdAsync(Guid id);

    // Ordered by name.
    Task<List<Scope>> GetByIdsAsync(IReadOnlyCollection<Guid> ids);

    // Ordered by name. SearchTerm matches the name and the display name.
    Task<KeysetPagedList<Scope>> GetPagedListAsync(ScopePagedListQuery query);

    // Ordered by name.
    Task<List<Scope>> GetByResourceServerIdAsync(Guid resourceServerId);

    // Scopes that are not tied to a resource server. Ordered by name.
    Task<List<Scope>> GetGlobalAsync();

    // Unknown names are ignored. Ordered by name.
    Task<List<Scope>> GetByNamesAsync(IReadOnlyCollection<string> names);

    Task<bool> NameExistsAsync(string name, Guid? excludeId = null);

    Task<bool> IsAssignedToClientsAsync(Guid scopeId);

    Task<bool> AnyForResourceServerAsync(Guid resourceServerId);

    Task CreateAsync(Scope scope);

    Task UpdateAsync(Scope scope);

    Task DeleteAsync(Guid id);
}
