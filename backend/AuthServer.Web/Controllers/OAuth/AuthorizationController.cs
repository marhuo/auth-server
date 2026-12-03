//AuthorizeController.cs
using AuthServer.Domain.Clients;
using AuthServer.Application.OAuth.Services;
using AuthServer.Application.Scopes.Services;
using AuthServer.Application.Organizations.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using System.Security.Claims;
using System.Text.RegularExpressions;

namespace AuthServer.Web.Controllers.OAuth;

public class AuthorizeController(
    ClientAuthenticationService clientService,
    OrganizationService organizationService,
    AuthorizationCodeService authorizationCodeService,
    ScopeService scopeService,
    UserAuthenticationService userService) : Controller
{
    private static readonly Regex CodeChallengeRegex = new(@"^[A-Za-z0-9_-]{43}\z", RegexOptions.Compiled);

    [HttpGet("~/connect/authorize")]
    public async Task<IActionResult> Authorize()
    {
        if (Request.Query.Any(p => p.Value.Count > 1))
        {
            return BadRequest("Duplicate parameters are not allowed.");
        }

        var clientId = Request.Query["client_id"].ToString();
        var redirectUri = Request.Query["redirect_uri"].ToString();
        // CSRF protection for the client: the client sends a random value and checks that the same
        // value comes back. The auth server only returns it unchanged.
        var state = Request.Query["state"].ToString();

        var client = await clientService.FindActiveAsync(clientId);
        if (client is null || !client.IsRedirectUriAllowed(redirectUri))
        {
            return BadRequest("Invalid client_id or redirect_uri.");
        }
        // Only authorization code flow is supported
        if (Request.Query["response_type"] != "code")
        {
            return RedirectError(redirectUri, state, "unsupported_response_type", "Only response_type=code is supported.");
        }

        if (!client.IsGrantTypeAllowed(GrantTypes.AuthorizationCode))
        {
            return RedirectError(redirectUri, state, "unauthorized_client", "The client is not allowed to use the authorization code flow.");
        }

        // PKCE: code_challenge = SHA-256 of a secret (code_verifier) that only the client knows.
        var codeChallenge = Request.Query["code_challenge"].ToString();
        if (Request.Query["code_challenge_method"] != "S256" || !CodeChallengeRegex.IsMatch(codeChallenge))
        {
            return RedirectError(redirectUri, state, "invalid_request", "A valid S256 code_challenge is required.");
        }

        var scopeNames = Request.Query["scope"].ToString()
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Distinct()
            .ToList();

        var scopeIds = await scopeService.GetIdsByNamesAsync(scopeNames);

        if (!client.AreScopesAllowed(scopeIds) || scopeIds.Count != scopeNames.Count)
        {
            return RedirectError(redirectUri, state, "invalid_scope", "One or more scopes are not allowed for this client.");
        }

        // Is the user already signed in to the auth server (the sign-in cookie)?
        var authentication = await HttpContext.AuthenticateAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        if (!authentication.Succeeded)
        {
            // prompt=create (OpenID Connect): the product asks for registration, e.g. from its "Try it
            // free" button. The same page signs in and registers; only the heading differs.
            var create = Request.Query["prompt"] == "create";

            // login_hint (OpenID Connect): the email to fill in, e.g. from an invitation link.
            var loginHint = Request.Query["login_hint"].ToString();

            return RedirectToPage("/Login", new
            {
                returnUrl = Request.Path + Request.QueryString,
                create = create ? true : (bool?)null,
                email = loginHint == "" ? null : loginHint
            });
        }

        // The sign-in cookie is validated only periodically (UserSessionValidator), so check here too
        // that a locked user does not get an authorization code.
        var user = Guid.TryParse(authentication.Principal?.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)
            ? await userService.GetByIdAsync(userId)
            : null;

        // The cookie points to a user that does not exist (e.g. the database was recreated in
        // development): sign out and show the login page instead of an error.
        if (user is null)
        {
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return RedirectToPage("/Login", new { returnUrl = Request.Path + Request.QueryString });
        }

        if (!user.CanSignIn)
        {
            return RedirectError(redirectUri, state, "access_denied", "The user is not allowed to sign in.");
        }

        // Signed in, but login_hint (e.g. from an invitation link) is another email: force a sign-in with that email.
        // Rare: e.g. a user has two accounts (personal and work email) and is signed in with the other one.
        var hint = Request.Query["login_hint"].ToString();
        if (hint != "" && Domain.Users.User.NormalizeEmail(hint) != user.NormalizedEmail)
        {
            return RedirectToPage("/Login", new { returnUrl = Request.Path + Request.QueryString, email = hint });
        }

        // Which organization (organization) the tokens are for.
        var userOrganizationIds = await GetUserOrganizationIdsAsync(userId, client);
        var chosenOrganizationId = GetChosenOrganizationId();
        Guid? organizationId;

        // 1. The user chose an organization on the selection page: use it, if the user belongs to it.
        if (chosenOrganizationId is not null)
        {
            if (!userOrganizationIds.Contains(chosenOrganizationId.Value))
            {
                return RedirectError(redirectUri, state, "access_denied", "The user has no access to the chosen organization.");
            }

            organizationId = chosenOrganizationId;
        }
        // 2. Exactly one organization: use it.
        else if (userOrganizationIds.Count == 1)
        {
            organizationId = userOrganizationIds[0];
        }
        // 3. Several organizations: let the user choose.
        else if (userOrganizationIds.Count > 1)
        {
            return RedirectToPage("/SelectOrganization", new { returnUrl = Request.Path + Request.QueryString });
        }
        // 4. Only one organization may use the client (client.OrganizationId), and the user is not in it:
        //    no access.
        else if (client.OrganizationId is not null)
        {
            return RedirectError(redirectUri, state, "access_denied", "The user has no access to the client's organization.");
        }
        // 5. None: sign in without one. The tokens have no org_id and no roles, and the product
        //    lets the user create an organization (POST api/organization) and signs them in again.
        else
        {
            organizationId = null;
        }

        var nonce = Request.Query["nonce"].ToString();

        var code = await authorizationCodeService.CreateAsync(
            client.Id,
            userId,
            organizationId,
            redirectUri,
            scopeNames,
            codeChallenge,
            string.IsNullOrEmpty(nonce) ? null : nonce);

        var parameters = new Dictionary<string, string?> { ["code"] = code };
        if (!string.IsNullOrEmpty(state))
        {
            parameters["state"] = state;
        }

        return Redirect(QueryHelpers.AddQueryString(redirectUri, parameters));
    }

    // Organizations where the user has roles in the client's product. A client of one organization
    // only (client.OrganizationId) counts only that one.
    private async Task<List<Guid>> GetUserOrganizationIdsAsync(Guid userId, Client client)
    {
        var organizationIds = await organizationService.GetUserOrganizationIdsAsync(userId, client.TargetResourceServerId);

        return client.OrganizationId is { } clientOrganizationId
            ? organizationIds.Where(t => t == clientOrganizationId).ToList()
            : organizationIds;
    }

    // The organization the user chose on the selection page (SelectOrganization adds it to the address as
    // "organization"), or null when the user has not chosen. An invalid value gives Guid.Empty, which the
    // user never belongs to.
    private Guid? GetChosenOrganizationId()
    {
        var value = Request.Query["organization"].ToString();
        if (value == "")
        {
            return null;
        }

        return Guid.TryParse(value, out var id) ? id : Guid.Empty;
    }

    private IActionResult RedirectError(string redirectUri, string state, string error, string description)
    {
        var parameters = new Dictionary<string, string?>
        {
            ["error"] = error,
            ["error_description"] = description
        };

        if (!string.IsNullOrEmpty(state))
        {
            parameters["state"] = state;
        }

        return Redirect(QueryHelpers.AddQueryString(redirectUri, parameters));
    }
}
