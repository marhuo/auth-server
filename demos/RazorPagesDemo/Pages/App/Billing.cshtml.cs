using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace RazorPagesDemo.Pages.App;

public class BillingModel(OrganizationStore organizations) : PageModel
{
    public Organization? Organization { get; private set; }

    public void OnGet()
    {
        Organization = organizations.Get(User.OrganizationId());
    }

    // Marks the organization as paid. Only organization admins may buy.
    public IActionResult OnPost()
    {
        if (!User.IsOrganizationAdmin())
            return Forbid();

        var organizationId = User.OrganizationId();
        var organization = organizations.Get(organizationId) ?? new Organization(organizationId, Paid: false, PaidAt: null);
        organizations.Save(organization with { Paid = true, PaidAt = DateTimeOffset.UtcNow });

        return RedirectToPage();
    }
}
