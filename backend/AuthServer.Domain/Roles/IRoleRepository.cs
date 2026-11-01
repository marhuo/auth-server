namespace AuthServer.Domain.Roles;

public interface IRoleRepository
{
    Task<Role?> GetByIdAsync(Guid id);

    // Ordered by name.
    Task<List<Role>> GetByIdsAsync(IReadOnlyCollection<Guid> ids);

    Task<KeysetPagedList<Role>> GetPagedListAsync(RolePagedListQuery query);

    // Organization role ids by name; auth server roles are never found. Names normalized with Role.NormalizeName.
    Task<Dictionary<string, Guid>> GetOrganizationRoleIdsByRoleNamesAsync(IReadOnlyCollection<string> names);

    Task<bool> NameExistsAsync(string name, Guid? excludeId = null);

    Task<bool> AnyForResourceServerAsync(Guid resourceServerId);

    Task CreateAsync(Role role);

    Task UpdateAsync(Role role);

    Task DeleteAsync(Guid id);
}
