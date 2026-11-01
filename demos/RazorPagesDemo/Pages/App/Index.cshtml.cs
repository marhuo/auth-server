using Microsoft.AspNetCore.Mvc.RazorPages;

namespace RazorPagesDemo.Pages.App;

public class IndexModel(OrganizationStore organizations) : PageModel
{
    public Organization? Organization { get; private set; }

    public void OnGet()
    {
        Organization = organizations.Get(User.OrganizationId());
    }
}
