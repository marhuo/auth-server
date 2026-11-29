using AuthServer.Application.OAuth.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;

namespace AuthServer.Web.Controllers.OAuth;

public class LogoutController(ClientAuthenticationService clientService, TokenService tokenService) : Controller
{
    // RP-initiated logout (OpenID Connect). The user is always signed out. The redirect back to the app
    // needs the client, from client_id or id_token_hint: post_logout_redirect_uri must be registered for
    // that client. Without them the user goes to the login page.
    [HttpGet("~/connect/logout")]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);

        var clientId = Request.Query["client_id"].ToString();
        var idTokenHint = Request.Query["id_token_hint"].ToString();
        var redirectUri = Request.Query["post_logout_redirect_uri"].ToString();
        var state = Request.Query["state"].ToString();

        // The ID token the app got at sign-in: its aud is the client.
        if (idTokenHint != "")
        {
            var hintClientId = await tokenService.GetIdTokenClientIdAsync(idTokenHint);

            // Not a valid ID token, or another client than client_id.
            if (hintClientId is null || (clientId != "" && clientId != hintClientId))
            {
                return RedirectToPage("/Login");
            }

            clientId = hintClientId;
        }

        var client = clientId == "" ? null : await clientService.FindActiveAsync(clientId);
        if (client is null || !client.IsPostLogoutRedirectUriAllowed(redirectUri))
        {
            return RedirectToPage("/Login");
        }

        return Redirect(state == ""
            ? redirectUri
            : QueryHelpers.AddQueryString(redirectUri, "state", state));
    }
}
