using AuthServer.Web.Authentication;
using AuthServer.Application.Roles.Services;
using AuthServer.Application.Organizations.Services;
using AuthServer.Application.Users.Services;
using AuthServer.Web.Controllers.Api.Dto;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using AppOrganizationCreateRequest = AuthServer.Application.Organizations.Messages.OrganizationCreateRequest;
using AppOrganizationDomainCreateRequest = AuthServer.Application.Organizations.Messages.OrganizationDomainCreateRequest;
using AppOrganizationDomainDto = AuthServer.Application.Organizations.Messages.OrganizationDomainDto;
using AppUserInviteRequest = AuthServer.Application.Users.Messages.UserInviteRequest;
using AppUserRoleDto = AuthServer.Application.Users.Messages.UserRoleDto;

namespace AuthServer.Web.Controllers.Api;

[ApiController]
[Route("api/[controller]")]
[Authorize(Policy = AuthorizationPolicies.ExternalApi)]
public class OrganizationController(
    OrganizationService organizationService,
    OrganizationDomainService domainService,
    UserService userService,
    RoleService roleService) : ControllerBase
{
    [HttpPost]
    public async Task<ActionResult<OrganizationCreateResponse>> Create(OrganizationCreateRequest request)
    {
        // Resolved before the organization is created, so unknown role names do not leave an organization without an admin.
        var roleIds = await roleService.GetRequiredOrganizationRoleIdsByRoleNamesAsync(
            request.AdminRoleNames, nameof(request.AdminRoleNames));

        var organizationId = await organizationService.CreateAsync(new AppOrganizationCreateRequest { Name = request.Name });
        var userId = await userService.InviteAsync(new AppUserInviteRequest
        {
            Email = request.AdminEmail,
            ClientId = request.ClientId,
            Language = request.Language,
            // Always with the organization: the external API must never give auth server roles, and an
            // auth server role with an organization is rejected by the validator.
            UserRoles = roleIds.Select(id => new AppUserRoleDto { RoleId = id, OrganizationId = organizationId }).ToList()
        });

        // The slug is generated from the name when the organization is created.
        var organization = await organizationService.GetByIdAsync(organizationId)
            ?? throw new InvalidOperationException($"Organization {organizationId} was not found after it was created.");

        return new OrganizationCreateResponse { OrganizationId = organizationId, UserId = userId, Slug = organization.Slug };
    }

    [HttpGet("{organizationId:guid}/domain")]
    public async Task<List<OrganizationDomainDto>> GetDomains(Guid organizationId)
    {
        var domains = await domainService.GetByOrganizationIdAsync(organizationId);
        return domains.Select(ToDto).ToList();
    }

    [HttpPost("{organizationId:guid}/domain")]
    public async Task<ActionResult<OrganizationDomainDto>> CreateDomain(Guid organizationId, OrganizationDomainCreateRequest request)
    {
        var domain = await domainService.CreateAsync(new AppOrganizationDomainCreateRequest
        {
            OrganizationId = organizationId,
            Name = request.Name
        });

        return StatusCode(StatusCodes.Status201Created, ToDto(domain));
    }

    // Reads the domain's DNS. Fails with an error if the TXT record is not there yet.
    [HttpPost("{organizationId:guid}/domain/{id:guid}/verify")]
    public async Task<OrganizationDomainDto> VerifyDomain(Guid organizationId, Guid id) =>
        ToDto(await domainService.VerifyAsync(organizationId, id));

    [HttpDelete("{organizationId:guid}/domain/{id:guid}")]
    public async Task<IActionResult> DeleteDomain(Guid organizationId, Guid id)
    {
        await domainService.DeleteAsync(organizationId, id);
        return NoContent();
    }

    private static OrganizationDomainDto ToDto(AppOrganizationDomainDto domain) => new()
    {
        Id = domain.Id,
        Name = domain.Name,
        TxtRecord = domain.TxtRecord,
        VerifiedAt = domain.VerifiedAt
    };
}
