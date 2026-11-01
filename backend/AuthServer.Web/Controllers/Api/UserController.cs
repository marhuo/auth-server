using AuthServer.Web.Authentication;
using AuthServer.Application.Roles.Services;
using AuthServer.Application.Users.Services;
using AuthServer.Web.Controllers.Api.Dto;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using AppUserInviteRequest = AuthServer.Application.Users.Messages.UserInviteRequest;
using AppUserRoleDto = AuthServer.Application.Users.Messages.UserRoleDto;
using AppUserRemoveFromOrganizationRequest = AuthServer.Application.Users.Messages.UserRemoveFromOrganizationRequest;

namespace AuthServer.Web.Controllers.Api;

[ApiController]
[Route("api/[controller]")]
[Authorize(Policy = AuthorizationPolicies.ExternalApi)]
public class UserController(UserService userService, RoleService roleService) : ControllerBase
{
    [HttpPost("invite")]
    public async Task<ActionResult<UserInviteResponse>> Invite(UserInviteRequest request)
    {
        var roleIds = await roleService.GetRequiredOrganizationRoleIdsByRoleNamesAsync(request.RoleNames, nameof(request.RoleNames));

        var userId = await userService.InviteAsync(new AppUserInviteRequest
        {
            Email = request.Email,
            ClientId = request.ClientId,
            Language = request.Language,
            // Always with the organization: the external API must never give auth server roles, and an
            // auth server role with an organization is rejected by the validator.
            UserRoles = roleIds.Select(id => new AppUserRoleDto { RoleId = id, OrganizationId = request.OrganizationId }).ToList()
        });

        return new UserInviteResponse { UserId = userId };
    }

    // Removes the user's roles of the product (resourceServer = its audience) in the organization.
    // The user's other roles stay; users are never deleted.
    [HttpDelete("{userId:guid}/organization/{organizationId:guid}")]
    public async Task<IActionResult> RemoveFromOrganization(Guid userId, Guid organizationId, [FromQuery] string resourceServer)
    {
        await userService.RemoveFromOrganizationAsync(new AppUserRemoveFromOrganizationRequest
        {
            UserId = userId,
            OrganizationId = organizationId,
            ResourceServerAudience = resourceServer
        });

        return NoContent();
    }
}
