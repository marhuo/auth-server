using AuthServer.Application.Organizations.Messages;
using AuthServer.Application.Organizations.Services;
using AuthServer.Domain.Clients;
using AuthServer.Application.OAuth.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;
using System.Security.Claims;

namespace AuthServer.Web.Pages;

[Authorize]
public class SelectOrganizationModel(OrganizationService organizationService, ClientAuthenticationService clientService) : PageModel
{
    [BindProperty(SupportsGet = true)]
    public string? ReturnUrl { get; set; }

    public List<OrganizationDto> Organizations { get; private set; } = [];

    public async Task<IActionResult> OnGetAsync()
    {
        if (!IsValidReturnUrl())
        {
            return LocalRedirect("/");
        }

        var client = await FindClientAsync();
        if (client is null)
        {
            return LocalRedirect("/");
        }

        Organizations = await organizationService.GetUserOrganizationsAsync(GetUserId(), client.TargetResourceServerId);
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(Guid organizationId)
    {
        if (!IsValidReturnUrl())
        {
            return LocalRedirect("/");
        }

        var client = await FindClientAsync();
        if (client is null)
        {
            return LocalRedirect("/");
        }

        var organizations = await organizationService.GetUserOrganizationsAsync(GetUserId(), client.TargetResourceServerId);
        if (!organizations.Any(t => t.Id == organizationId))
        {
            return Forbid();
        }

        return LocalRedirect(QueryHelpers.AddQueryString(ReturnUrl!, "organization", organizationId.ToString()));
    }

    private async Task<Client?> FindClientAsync()
    {
        var queryStart = ReturnUrl!.IndexOf('?');
        if (queryStart < 0)
        {
            return null;
        }

        var query = QueryHelpers.ParseQuery(ReturnUrl[queryStart..]);
        return await clientService.FindActiveAsync(query["client_id"].ToString());
    }


    private bool IsValidReturnUrl() => !string.IsNullOrWhiteSpace(ReturnUrl) && Url.IsLocalUrl(ReturnUrl);

    private Guid GetUserId() => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
}