using AuthServer.Domain.Clients;
using AuthServer.Domain.ResourceServers;
using AuthServer.Domain.Roles;
using AuthServer.Domain.Scopes;
using AuthServer.Infrastructure.Persistence.Ef;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using AuthServer.Domain.Users;
namespace AuthServer.Infrastructure.Persistence.Seed;

public static class DevDatabaseSeeder
{
    public static async Task SeedAsync(IServiceProvider services)
    {
        var db = services.GetRequiredService<AuthDbContext>();



        await db.CreateOrganizationsAsync([
            "Acme Corporation", "Globex", "Initech", "Umbrella Group", "Stark Industries",
            "Wayne Enterprises", "Hooli", "Pied Piper", "Vandelay Industries", "Soylent Corp",
            "Cyberdyne Systems", "Tyrell Corporation", "Wonka Industries", "Oscorp", "Massive Dynamic",
            "Aperture Science", "Black Mesa", "Nakatomi Trading", "Gringotts", "Monsters Inc",
        ]);

        await CreateReactDemo(services);
        await CreateRazorPagesDemo(db);
    }

    // demos/RazorPagesDemo: a product that is sold online (docs/saas-myynti-ja-rekisteroityminen.md).
    // No users or organizations: the demo creates them through the external API.
    private static async Task CreateRazorPagesDemo(AuthDbContext db)
    {
        var resourceServerId = await db.CreateResourceServerIfNotExistsAsync("razor-pages-demo", "Razor Pages demo");
        var organizationAdminRoleId = await db.CreateRoleIfNotExistsAsync(resourceServerId, "razor_pages_demo_organization_admin", "Organisaation ylläpitäjä: saa ostaa ja kutsua käyttäjiä");
        var userRoleId = await db.CreateRoleIfNotExistsAsync(resourceServerId, "razor_pages_demo_user", "Käyttäjä");

        // Signs in users.
        await db.CreateConfidentialClientIfNotExistsAsync(
            type: ClientTypes.ConfidentialApplication,
            clientId: "razor-pages-demo-web",
            displayName: "Razor Pages demo web",
            secret: "razor-pages-demo-web-secret",
            targetResourceServerId: resourceServerId,
            redirectUris: ["https://localhost:5101/signin-oidc"],
            postLogoutRedirectUris: ["https://localhost:5101/signout-callback-oidc"],
            allowedScopeIds: await db.GetScopeIdsByNamesAsync(["openid", "profile", "email", "offline_access"]),
            initiateLoginUri: "https://localhost:5101/account/login");

        // The backend client that the app creates with every resource server (ResourceServerService.CreateAsync):
        // The demo's server calls the external API with it (POST api/organization, POST api/user/invite).
        // Its target is the auth server.
        await db.CreateConfidentialClientIfNotExistsAsync(
            type: ClientTypes.ConfidentialMachine,
            clientId: ResourceServer.BackendClientId("razor-pages-demo"),
            displayName: ResourceServer.BackendClientDisplayName("Razor Pages demo"),
            secret: "razor-pages-demo-backend-secret",
            targetResourceServerId: (await db.ResourceServers.SingleAsync(r => r.IsAuthServer)).Id,
            redirectUris: [],
            postLogoutRedirectUris: [],
            allowedScopeIds: await db.GetScopeIdsByNamesAsync([SystemScopes.AuthServerApi]));

        var organization1Id = await db.CreateOrganizationIfNotExistsAsync("razor-organization-1", "razor-organization-1");
        var organizationAdmin1Id = await db.CreateUserIfNotExistsAsync("razor-organization-1-admin@example.com");
        await db.CreateUserRoleIfNotExistAsync(organizationAdmin1Id, organizationAdminRoleId, organization1Id);

        var organization2Id = await db.CreateOrganizationIfNotExistsAsync("razor-organization-2", "razor-organization-2");
        var organizationAdmin2Id = await db.CreateUserIfNotExistsAsync("razor-organization-2-admin@example.com");
        await db.CreateUserRoleIfNotExistAsync(organizationAdmin2Id, organizationAdminRoleId, organization2Id);

        // User 1 belongs to both organizations
        var organizationUser1Id = await db.CreateUserIfNotExistsAsync("razor-user-1@example.com");
        await db.CreateUserRoleIfNotExistAsync(organizationUser1Id, userRoleId, organization1Id);
        await db.CreateUserRoleIfNotExistAsync(organizationUser1Id, userRoleId, organization2Id);

        //User 2 belongs only to organization 1
        var organizationUser2Id = await db.CreateUserIfNotExistsAsync("razor-user-2@example.com");
        await db.CreateUserRoleIfNotExistAsync(organizationUser2Id, userRoleId, organization1Id);
    }

    private static async Task<List<(Guid OrganizationId, string OrganizationName)>> CreateOrganizationsAsync(this AuthDbContext db, params string[] organizationNames)
    {
        var organizations = new List<(Guid OrganizationId, string OrganizationName)>();

        foreach (var organizationName in organizationNames)
        {
            var organizationId = await db.CreateOrganizationIfNotExistsAsync(organizationName, ToSlug(organizationName));
        }

        return organizations;
    }

    private static string ToSlug(string value) =>
        string.Join('-', value.Trim().ToLowerInvariant()
            .Split(' ', StringSplitOptions.RemoveEmptyEntries));

    private static async Task CreateReactDemo(IServiceProvider services)
    {
        var db = services.GetRequiredService<AuthDbContext>();

        var resourceServerId = await db.CreateResourceServerIfNotExistsAsync("react-demo", "React demo api");
        var scopeId = await db.CreateScopeIfNotExistsAsync("react-demo.api", "React demo API", resourceServerId, false);

        var clientScopes = await db.GetScopeIdsByNamesAsync(["openid", "profile", "offline_access", "email", "react-demo.api"]);
        var managerRoleId = await db.CreateRoleIfNotExistsAsync(resourceServerId, "react_demo_manager", "React demo app manager");
        var workerRoleId = await db.CreateRoleIfNotExistsAsync(resourceServerId, "react_demo_worker", "React demo app worker");

        var userId = await db.CreateUserIfNotExistsAsync("matti@example.com");

        var acmeId = await db.GetOrganizationIdByNameAsync("Acme Corporation") ?? throw new InvalidOperationException("Acme Corporation id not found");
        var globexId = await db.GetOrganizationIdByNameAsync("Globex") ?? throw new InvalidOperationException("Gobex id not found");

        await db.CreateUserRoleIfNotExistAsync(userId, managerRoleId, acmeId);
        await db.CreateUserRoleIfNotExistAsync(userId, workerRoleId, globexId);

        await db.CreatePublicApplicationClientIfNotExistsAsync(
           clientId: "react-demo-ui",
           displayName: "React demo ui",
           organizationId: null,
           targetResourceServerId: resourceServerId,
           redirectUris: ["https://localhost:4010/callback"],
           postLogoutRedirectUris: ["https://localhost:4010/"],
           allowedScopeIds: clientScopes
       );


    }

}