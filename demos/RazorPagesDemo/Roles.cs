using System.Security.Claims;
using System.Text.Json;

namespace RazorPagesDemo;

// The demo's roles. An organization admin may buy and invite users.
public static class Roles
{
    public const string OrganizationAdmin = "razor_pages_demo_organization_admin";
    public const string User = "razor_pages_demo_user";

    public const string OrganizationAdminPolicy = "OrganizationAdmin";
}

// Reads the signed-in user's details from the token.
public static class ClaimsPrincipalExtensions
{
    // The user's organization. Throws if there is none.
    public static Guid OrganizationId(this ClaimsPrincipal user) =>
        user.FindOrganizationId() ?? throw new InvalidOperationException("The ID token has no org_id.");

    // The user's organization, or null if the user has not created one yet.
    public static Guid? FindOrganizationId(this ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirstValue("org_id"), out var id) ? id : null;

    public static string Email(this ClaimsPrincipal user) => user.Identity?.Name ?? "";

    public static List<string> RoleNames(this ClaimsPrincipal user) =>
        user.FindAll("role").Select(c => c.Value).ToList();

    public static bool IsOrganizationAdmin(this ClaimsPrincipal user) => user.IsInRole(Roles.OrganizationAdmin);

    // The user's organizations in this app, from connect/userinfo.
    public static List<UserOrganization> Organizations(this ClaimsPrincipal user) =>
        user.FindAll("organizations").Select(c => JsonSerializer.Deserialize<UserOrganization>(c.Value, JsonOptions)!).ToList();

    // The name of the signed-in organization, from the auth server.
    public static string OrganizationName(this ClaimsPrincipal user) =>
        user.Organizations().FirstOrDefault(t => t.Id == user.FindOrganizationId())?.Name ?? "";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
}

public record UserOrganization(Guid Id, string Name);
