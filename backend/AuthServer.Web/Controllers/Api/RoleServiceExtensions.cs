using AuthServer.Application.Roles.Services;
using AuthServer.Domain.Common;

namespace AuthServer.Web.Controllers.Api;

public static class RoleServiceExtensions
{
    // Tenant role names to ids; auth server roles are never found. Throws when a name is not found.
    public static async Task<List<Guid>> GetRequiredTenantRoleIdsByRoleNamesAsync(
        this RoleService roleService, IReadOnlyCollection<string> names, string key)
    {
        var idsByName = await roleService.GetTenantRoleIdsByRoleNamesAsync(names);

        var missing = idsByName.Where(p => p.Value is null).Select(p => p.Key).ToList();
        if (missing.Count > 0)
            throw new ValidationException(key, ErrorCode.NotFound,
                $"Unknown roles: {string.Join(", ", missing)}",
                $"Tuntemattomia rooleja: {string.Join(", ", missing)}");

        return idsByName.Values.Select(id => id!.Value).Distinct().ToList();
    }
}
