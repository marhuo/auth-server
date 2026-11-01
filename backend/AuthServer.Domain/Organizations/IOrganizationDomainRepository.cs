namespace AuthServer.Domain.Organizations;

public interface IOrganizationDomainRepository
{
    Task<OrganizationDomain?> GetByIdAsync(Guid id);

    // Ordered by name.
    Task<List<OrganizationDomain>> GetByOrganizationIdAsync(Guid organizationId);

    // Verified domains of all organizations, ordered by id: the next batch after afterId.
    Task<List<OrganizationDomain>> GetVerifiedBatchAsync(Guid? afterId, int batchSize);

    Task<bool> NameExistsInOrganizationAsync(Guid organizationId, string name);

    Task<bool> VerifiedByOtherOrganizationAsync(string name, Guid organizationId);

    Task CreateAsync(OrganizationDomain domain);

    Task UpdateAsync(OrganizationDomain domain);

    Task DeleteAsync(Guid id);
}
