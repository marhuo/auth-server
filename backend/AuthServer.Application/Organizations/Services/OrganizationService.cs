using AuthServer.Application.Common.Messages;
using AuthServer.Application.Organizations.Messages;
using AuthServer.Domain.Common;
using AuthServer.Domain.Roles;
using AuthServer.Domain.Organizations;
using AuthServer.Domain.Users;

namespace AuthServer.Application.Organizations.Services;

public class OrganizationService(
    IOrganizationRepository organizations,
    IUserRepository users,
    IRoleRepository roles,
    OrganizationValidator validator,
    TimeProvider timeProvider)
{
    public async Task<OrganizationDto?> GetByIdAsync(Guid id)
    {
        var organization = await organizations.GetByIdAsync(id);
        return organization is null ? null : OrganizationDto.ToDto(organization);
    }

    public async Task<List<OrganizationDto>> GetByIdsAsync(IReadOnlyCollection<Guid> ids)
    {
        var list = await organizations.GetByIdsAsync(ids);
        return list.Select(OrganizationDto.ToDto).ToList();
    }

    public async Task<KeysetPagedListDto<OrganizationDto>> GetPagedListAsync(KeysetPagedListRequest request)
    {
        var pagedList = await organizations.GetPagedListAsync(new KeysetPagedListQuery
        {
            After = request.After,
            PageSize = request.PageSize,
            SearchTerm = request.SearchTerm
        });

        return pagedList.ToDto(OrganizationDto.ToDto);
    }

    // Organizations the user can sign in to through a client of the resource server.
    public async Task<List<OrganizationDto>> GetUserOrganizationsAsync(Guid userId, Guid resourceServerId)
    {
        var list = await LoadUserOrganizationsAsync(userId, resourceServerId);
        return list.Select(OrganizationDto.ToDto).ToList();
    }

    public async Task<List<Guid>> GetUserOrganizationIdsAsync(Guid userId, Guid resourceServerId)
    {
        var list = await LoadUserOrganizationsAsync(userId, resourceServerId);
        return list.Select(t => t.Id).ToList();
    }

    public async Task<Guid> CreateAsync(OrganizationCreateRequest request)
    {
        validator.ValidateCreate(request);

        var organization = Organization.Create(
            name: request.Name,
            slug: await GetFreeSlugAsync(request.Name),
            now: timeProvider.GetUtcNow());

        await organizations.CreateAsync(organization);
        return organization.Id;
    }

    // Two concurrent creates with the same name may still pick the same slug; the unique index then
    // rejects the second one with a "slug is taken" error.
    private async Task<string> GetFreeSlugAsync(string name)
    {
        const int maxAttempts = 1000;

        for (var number = 1; number <= maxAttempts; number++)
        {
            var slug = Organization.SlugFromName(name.Trim(), number);
            if (!await organizations.SlugExistsAsync(slug))
                return slug;
        }

        throw new InvalidOperationException($"No free slug found for organization name '{name}'.");
    }

    public async Task UpdateAsync(OrganizationUpdateRequest request)
    {
        var organization = await LoadAsync(request.Id);

        await validator.ValidateUpdateAsync(organization, request);

        organization.SetName(request.Name);
        organization.SetSlug(request.Slug);

        await organizations.UpdateAsync(organization);
    }

    public async Task SuspendAsync(OrganizationSuspendRequest request)
    {
        validator.ValidateSuspend(request);

        var organization = await LoadAsync(request.Id);

        organization.Suspend(request.SuspensionReason, timeProvider.GetUtcNow());

        await organizations.UpdateAsync(organization);
    }

    public async Task UnsuspendAsync(Guid id)
    {
        var organization = await LoadAsync(id);

        organization.Unsuspend();

        await organizations.UpdateAsync(organization);
    }

    public async Task DeleteAsync(Guid id)
    {
        var organization = await LoadAsync(id);

        await validator.ValidateDeleteAsync(organization);

        await organizations.DeleteAsync(organization.Id);
    }

    // Deletes organizations that nothing points to, e.g. created in the admin UI and left empty.
    // Returns the number of deleted organizations.
    public Task<int> DeleteUnusedAsync() =>
        organizations.DeleteUnusedAsync(timeProvider.GetUtcNow() - Organization.UnusedRetention);

    private async Task<Organization> LoadAsync(Guid id) =>
        await organizations.GetByIdAsync(id)
        ?? throw new ValidationException(Errors.NotFound(nameof(id), "Organization", "Asiakasta"));

    // Organizations that are not suspended and in which the user has a role of the resource server.
    // Ordered by normalized name.
    private async Task<List<Organization>> LoadUserOrganizationsAsync(Guid userId, Guid resourceServerId)
    {
        var user = await users.GetByIdAsync(userId);
        if (user is null)
            return [];

        var organizationRoles = user.Roles.Where(r => r.OrganizationId is not null).ToList();
        var resourceServerRoleIds = (await roles.GetByIdsAsync(organizationRoles.Select(r => r.RoleId).ToList()))
            .Where(r => r.ResourceServerId == resourceServerId)
            .Select(r => r.Id)
            .ToHashSet();

        var organizationIds = organizationRoles
            .Where(r => resourceServerRoleIds.Contains(r.RoleId))
            .Select(r => r.OrganizationId!.Value)
            .ToList();

        var list = await organizations.GetByIdsAsync(organizationIds);
        return list.Where(t => !t.IsSuspended).ToList();
    }
}
