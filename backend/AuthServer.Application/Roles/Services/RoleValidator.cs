using AuthServer.Application.Roles.Messages;
using AuthServer.Domain.Common;
using AuthServer.Domain.ResourceServers;
using AuthServer.Domain.Roles;
using AuthServer.Domain.Users;

namespace AuthServer.Application.Roles.Services;

public class RoleValidator(IRoleRepository roles, IResourceServerRepository resourceServers, IUserRepository users)
{
    public async Task ValidateCreateAsync(RoleCreateRequest request)
    {
        var name = request.Name.Trim();

        ValidateInput(name, request.Description.Trim());

        await ValidateResourceServerAsync(request.ResourceServerId);

        if (await roles.NameExistsAsync(name))
            throw new ValidationException(Role.NameTakenError());
    }

    public async Task ValidateUpdateAsync(Role role, RoleUpdateRequest request)
    {
        var name = request.Name.Trim();

        ValidateInput(name, request.Description.Trim());

        if (await IsAuthServerAsync(role.ResourceServerId))
            throw AuthServerRolesAreFixed(nameof(RoleUpdateRequest.ResourceServerId));

        await ValidateResourceServerAsync(request.ResourceServerId);

        var assigned = await users.IsRoleAssignedToAnyAsync(role.Id);

        if (assigned && role.ResourceServerId != request.ResourceServerId)
            throw new ValidationException(nameof(RoleUpdateRequest.ResourceServerId), ErrorCode.NotAllowed,
                "The resource server cannot be changed while the role is assigned to users.",
                "Resurssipalvelinta ei voi vaihtaa, kun rooli on annettu käyttäjille.");

        if (assigned && role.Name != name)
            throw new ValidationException(nameof(RoleUpdateRequest.Name), ErrorCode.NotAllowed,
                "The name cannot be changed while the role is assigned to users.",
                "Nimeä ei voi vaihtaa, kun rooli on annettu käyttäjille.");

        if (await roles.NameExistsAsync(name, excludeId: role.Id))
            throw new ValidationException(Role.NameTakenError());
    }

    public async Task ValidateDeleteAsync(Role role)
    {
        if (await IsAuthServerAsync(role.ResourceServerId))
            throw AuthServerRolesAreFixed("id");

        if (await users.IsRoleAssignedToAnyAsync(role.Id))
            throw new ValidationException("id", ErrorCode.NotAllowed,
                "The role cannot be deleted while it is assigned to users.",
                "Roolia ei voi poistaa, kun se on annettu käyttäjille.");
    }

    // Input errors are thrown before any check that needs the database.
    private static void ValidateInput(string name, string description)
    {
        var errors = new ErrorCollector();
        Role.ValidateName(errors, name);
        Role.ValidateDescription(errors, description);
        errors.ThrowIfAny();
    }

    private async Task ValidateResourceServerAsync(Guid resourceServerId)
    {
        var resourceServer = await resourceServers.GetByIdAsync(resourceServerId)
            ?? throw new ValidationException(
                Errors.NotFound(nameof(RoleCreateRequest.ResourceServerId), "Resource server", "Resurssipalvelinta"));

        if (resourceServer.IsAuthServer)
            throw AuthServerRolesAreFixed(nameof(RoleCreateRequest.ResourceServerId));
    }

    private async Task<bool> IsAuthServerAsync(Guid resourceServerId) =>
        (await resourceServers.GetByIdAsync(resourceServerId))?.IsAuthServer == true;

    private static ValidationException AuthServerRolesAreFixed(string key) =>
        new(key, ErrorCode.NotAllowed,
            "Roles of the auth server cannot be created, changed or deleted.",
            "Auth serverin rooleja ei voi luoda, muokata tai poistaa.");
}
