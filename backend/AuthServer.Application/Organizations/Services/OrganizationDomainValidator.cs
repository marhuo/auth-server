using AuthServer.Application.Organizations.Messages;
using AuthServer.Domain.Common;
using AuthServer.Domain.Organizations;

namespace AuthServer.Application.Organizations.Services;

public class OrganizationDomainValidator(IOrganizationRepository organizations, IOrganizationDomainRepository domains)
{
    public async Task ValidateCreateAsync(OrganizationDomainCreateRequest request)
    {
        var name = OrganizationDomain.NormalizeName(request.Name);

        var errors = new ErrorCollector();
        OrganizationDomain.ValidateName(errors, name);
        errors.ThrowIfAny();

        if (await organizations.GetByIdAsync(request.OrganizationId) is null)
            throw new ValidationException(Errors.NotFound(nameof(request.OrganizationId), "Organization", "Asiakasta"));

        if (await domains.NameExistsInOrganizationAsync(request.OrganizationId, name))
            throw new ValidationException(OrganizationDomain.AddedError());

        await ThrowIfVerifiedByOtherOrganizationAsync(name, request.OrganizationId);
    }

    public Task ValidateVerifyAsync(OrganizationDomain domain) =>
        ThrowIfVerifiedByOtherOrganizationAsync(domain.Name, domain.OrganizationId);

    private async Task ThrowIfVerifiedByOtherOrganizationAsync(string name, Guid organizationId)
    {
        if (await domains.VerifiedByOtherOrganizationAsync(name, organizationId))
            throw new ValidationException(OrganizationDomain.VerifiedByOtherOrganizationError());
    }
}
