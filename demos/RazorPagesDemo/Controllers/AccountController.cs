using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Mvc;
using Microsoft.IdentityModel.JsonWebTokens;

namespace RazorPagesDemo.Controllers;

// Sign-in actions. Each one sends the browser to the auth server; none has a page of its own.
[Route("account/[action]")]
public class AccountController(AuthServerApi authServer) : Controller
{
    // The auth server's parameter for the chosen organization. Program.cs adds it to the sign-in request.
    public const string OrganizationParameter = "organization";
    public const string LoginHintParameter = "login_hint";

    // The auth server's login page. Afterwards the user goes to /App. The invitation email link has
    // login_hint (the invited email): passed on, so the auth server fills in the email.
    [HttpGet]
    public IActionResult Login([FromQuery(Name = LoginHintParameter)] string? loginHint)
    {
        var properties = new OpenIdConnectChallengeProperties { RedirectUri = "/App" };
        if (!string.IsNullOrEmpty(loginHint))
            properties.Items[LoginHintParameter] = loginHint;
        return Challenge(properties);
    }

    // The auth server's registration page.
    [HttpGet]
    public IActionResult Register() =>
        Challenge(new OpenIdConnectChallengeProperties { RedirectUri = "/App", Prompt = "create" });

    // Signs out of the demo and of the auth server.
    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult Logout() =>
        SignOut(new AuthenticationProperties { RedirectUri = "/" },
            CookieAuthenticationDefaults.AuthenticationScheme,
            OpenIdConnectDefaults.AuthenticationScheme);

    // Switches to another organization with the refresh token: the browser does not visit the auth server.
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SwitchOrganization(Guid organizationId)
    {
        var result = await HttpContext.AuthenticateAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        var refreshToken = result.Properties?.GetTokenValue("refresh_token");

        var tokens = refreshToken is null ? null : await authServer.SwitchOrganizationAsync(refreshToken, organizationId);

        // No refresh token (signed in before it was asked for) or refused: sign in again to the organization.
        // The auth server remembers the user, so usually nothing is asked.
        if (tokens is null)
        {
            var challenge = new OpenIdConnectChallengeProperties { RedirectUri = "/App" };
            challenge.Items[OrganizationParameter] = organizationId.ToString();
            return Challenge(challenge);
        }

        // The same user with the new organization's org_id and roles from the new ID token.
        var idToken = new JsonWebToken(tokens.IdToken);
        var identity = (ClaimsIdentity)result.Principal!.Identity!;
        var claims = identity.Claims
            .Where(c => c.Type is not ("org_id" or "role"))
            .Concat(idToken.Claims.Where(c => c.Type is "org_id" or "role")
                .Select(c => new Claim(c.Type, c.Value)));

        var principal = new ClaimsPrincipal(new ClaimsIdentity(
            claims, identity.AuthenticationType, identity.NameClaimType, identity.RoleClaimType));

        var properties = result.Properties!;
        properties.UpdateTokenValue("access_token", tokens.AccessToken);
        properties.UpdateTokenValue("id_token", tokens.IdToken);
        properties.UpdateTokenValue("refresh_token", tokens.RefreshToken);
        properties.UpdateTokenValue("expires_at",
            DateTimeOffset.UtcNow.AddSeconds(tokens.ExpiresIn).ToString("o", CultureInfo.InvariantCulture));

        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, principal, properties);
        return Redirect("/App");
    }
}
