using AuthServer.Application.Common.Messages;
using AuthServer.Application.Tenants.Messages;
using AuthServer.Domain.Common;
using AuthServer.Domain.Roles;
using AuthServer.Domain.Tenants;
using AuthServer.Domain.Users;

namespace AuthServer.Application.Tenants.Services;

public class TenantService(
    ITenantRepository tenants,
    IUserRepository users,
    IRoleRepository roles,
    TenantValidator validator,
    TimeProvider timeProvider)
{
    public async Task<TenantDto?> GetByIdAsync(Guid id)
    {
        var tenant = await tenants.GetByIdAsync(id);
        return tenant is null ? null : TenantDto.ToDto(tenant);
    }

    public async Task<List<TenantDto>> GetByIdsAsync(IReadOnlyCollection<Guid> ids)
    {
        var list = await tenants.GetByIdsAsync(ids);
        return list.Select(TenantDto.ToDto).ToList();
    }

    public async Task<KeysetPagedListDto<TenantDto>> GetPagedListAsync(KeysetPagedListRequest request)
    {
        var pagedList = await tenants.GetPagedListAsync(new KeysetPagedListQuery
        {
            After = request.After,
            PageSize = request.PageSize,
            SearchTerm = request.SearchTerm
        });

        return pagedList.ToDto(TenantDto.ToDto);
    }

    // Tenants the user can sign in to through a client of the resource server.
    public async Task<List<TenantDto>> GetUserTenantsAsync(Guid userId, Guid resourceServerId)
    {
        var list = await LoadUserTenantsAsync(userId, resourceServerId);
        return list.Select(TenantDto.ToDto).ToList();
    }

    public async Task<List<Guid>> GetUserTenantIdsAsync(Guid userId, Guid resourceServerId)
    {
        var list = await LoadUserTenantsAsync(userId, resourceServerId);
        return list.Select(t => t.Id).ToList();
    }

    public async Task<Guid> CreateAsync(TenantCreateRequest request)
    {
        validator.ValidateCreate(request);

        var tenant = Tenant.Create(
            name: request.Name,
            slug: await GetFreeSlugAsync(request.Name),
            now: timeProvider.GetUtcNow());

        await tenants.CreateAsync(tenant);
        return tenant.Id;
    }

    // Two concurrent creates with the same name may still pick the same slug; the unique index then
    // rejects the second one with a "slug is taken" error.
    private async Task<string> GetFreeSlugAsync(string name)
    {
        const int maxAttempts = 1000;

        for (var number = 1; number <= maxAttempts; number++)
        {
            var slug = Tenant.SlugFromName(name.Trim(), number);
            if (!await tenants.SlugExistsAsync(slug))
                return slug;
        }

        throw new InvalidOperationException($"No free slug found for tenant name '{name}'.");
    }

    public async Task UpdateAsync(TenantUpdateRequest request)
    {
        var tenant = await LoadAsync(request.Id);

        await validator.ValidateUpdateAsync(tenant, request);

        tenant.SetName(request.Name);
        tenant.SetSlug(request.Slug);

        await tenants.UpdateAsync(tenant);
    }

    public async Task SuspendAsync(TenantSuspendRequest request)
    {
        validator.ValidateSuspend(request);

        var tenant = await LoadAsync(request.Id);

        tenant.Suspend(request.SuspensionReason, timeProvider.GetUtcNow());

        await tenants.UpdateAsync(tenant);
    }

    public async Task UnsuspendAsync(Guid id)
    {
        var tenant = await LoadAsync(id);

        tenant.Unsuspend();

        await tenants.UpdateAsync(tenant);
    }

    public async Task DeleteAsync(Guid id)
    {
        var tenant = await LoadAsync(id);

        await validator.ValidateDeleteAsync(tenant);

        await tenants.DeleteAsync(tenant.Id);
    }

    // Deletes tenants that nothing points to, e.g. created in the admin UI and left empty.
    // Returns the number of deleted tenants.
    public Task<int> DeleteUnusedAsync() =>
        tenants.DeleteUnusedAsync(timeProvider.GetUtcNow() - Tenant.UnusedRetention);

    private async Task<Tenant> LoadAsync(Guid id) =>
        await tenants.GetByIdAsync(id)
        ?? throw new ValidationException(Errors.NotFound(nameof(id), "Tenant", "Asiakasta"));

    // Tenants that are not suspended and in which the user has a role of the resource server.
    // Ordered by normalized name.
    private async Task<List<Tenant>> LoadUserTenantsAsync(Guid userId, Guid resourceServerId)
    {
        var user = await users.GetByIdAsync(userId);
        if (user is null)
            return [];

        var tenantRoles = user.Roles.Where(r => r.TenantId is not null).ToList();
        var resourceServerRoleIds = (await roles.GetByIdsAsync(tenantRoles.Select(r => r.RoleId).ToList()))
            .Where(r => r.ResourceServerId == resourceServerId)
            .Select(r => r.Id)
            .ToHashSet();

        var tenantIds = tenantRoles
            .Where(r => resourceServerRoleIds.Contains(r.RoleId))
            .Select(r => r.TenantId!.Value)
            .ToList();

        var list = await tenants.GetByIdsAsync(tenantIds);
        return list.Where(t => !t.IsSuspended).ToList();
    }
}
