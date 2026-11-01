using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace RazorPagesDemo.Pages;

// Lets a signed-in user without an organization create one.
public class CreateOrganizationModel(AuthServerApi authServer, OrganizationStore organizations) : PageModel
{
    [BindProperty]
    public string Name { get; set; } = "";

    public string? Error { get; private set; }

    public IActionResult OnGet() =>
        User.FindOrganizationId() is not null ? Redirect("/App") : Page();

    public async Task<IActionResult> OnPostAsync()
    {
        if (User.FindOrganizationId() is not null)
            return Redirect("/App");

        Name = Name.Trim();
        if (Name == "")
        {
            Error = "Anna nimi.";
            return Page();
        }

        try
        {
            // The signed-in user becomes the organization admin.
            var organizationId = await authServer.CreateOrganizationAsync(Name, User.Email());
            organizations.Save(new Organization(organizationId, Paid: false, PaidAt: null));
        }
        catch (AuthServerApiException e)
        {
            Error = e.Message;
            return Page();
        }

        // Signs in again to get the new organization into the token. No password is asked.
        return Challenge(new OpenIdConnectChallengeProperties { RedirectUri = "/App" });
    }
}
