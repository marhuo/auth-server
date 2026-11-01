using AuthServer.Application.Organizations.Messages;
using AuthServer.Domain.Clients;
using AuthServer.Domain.Common;
using AuthServer.Domain.Organizations;

namespace AuthServer.Application.Organizations.Services;

public class OrganizationValidator(IOrganizationRepository organizations, IClientRepository clients)
{
    // A taken slug is not an error here: the service numbers it (Organization.SlugFromName).
    public void ValidateCreate(OrganizationCreateRequest request)
    {
        var name = request.Name.Trim();

        var errors = new ErrorCollector();
        Organization.ValidateName(errors, name);
        errors.ThrowIfAny();

        // E.g. a name with no letters or digits gives an empty slug.
        Organization.ValidateSlug(errors, Organization.SlugFromName(name));
        errors.ThrowIfAny();
    }

    public async Task ValidateUpdateAsync(Organization organization, OrganizationUpdateRequest request)
    {
        var name = request.Name.Trim();
        var slug = Organization.NormalizeSlug(request.Slug);

        var errors = new ErrorCollector();
        Organization.ValidateName(errors, name);
        Organization.ValidateSlug(errors, slug);
        errors.ThrowIfAny();

        await ThrowIfSlugTakenAsync(slug, excludeId: organization.Id);
    }

    public void ValidateSuspend(OrganizationSuspendRequest request)
    {
        var errors = new ErrorCollector();
        Organization.ValidateSuspensionReason(errors, request.SuspensionReason.Trim());
        errors.ThrowIfAny();
    }

    // Only an organization nobody has signed in to: a product may have data for a used organization. Its user roles
    // (e.g. an invited admin who never came) are deleted with it.
    public async Task ValidateDeleteAsync(Organization organization)
    {
        if (organization.FirstSignInAt is not null)
            throw new ValidationException(Organization.UsedOrganizationDeleteError());

        if (await clients.AnyForOrganizationAsync(organization.Id))
            throw new ValidationException("id", ErrorCode.NotAllowed,
                "The organization cannot be deleted while it has clients.",
                "Asiakasta ei voi poistaa, kun sillä on clientteja.");
    }

    // Only the slug is unique; the name is a display name that several organizations may share.
    private async Task ThrowIfSlugTakenAsync(string slug, Guid? excludeId)
    {
        if (await organizations.SlugExistsAsync(slug, excludeId))
            throw new ValidationException(Organization.SlugTakenError());
    }
}
