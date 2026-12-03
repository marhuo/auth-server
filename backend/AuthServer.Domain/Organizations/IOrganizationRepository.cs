namespace AuthServer.Domain.Organizations;

public interface IOrganizationRepository
{
    Task<Organization?> GetByIdAsync(Guid id);

    // Ordered by normalized name.
    Task<List<Organization>> GetByIdsAsync(IReadOnlyCollection<Guid> ids);

    // Ordered by slug (unique, follows the name). SearchTerm matches the name (case-insensitive).
    Task<KeysetPagedList<Organization>> GetPagedListAsync(KeysetPagedListQuery query);

    Task<bool> SlugExistsAsync(string slug, Guid? excludeId = null);

    Task CreateAsync(Organization organization);

    Task UpdateAsync(Organization organization);

    // Physically deletes the organization with its user roles and domains.
    Task DeleteAsync(Guid id);

    // Physically deletes organizations that nothing points to (no user roles, clients or domains) and that
    // were created before the given time. Returns the number of deleted organizations.
    Task<int> DeleteUnusedAsync(DateTimeOffset createdBefore);
}
