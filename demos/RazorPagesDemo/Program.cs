using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using RazorPagesDemo;
using RazorPagesDemo.Controllers;

var builder = WebApplication.CreateBuilder(args);
var authServer = builder.Configuration.GetSection("AuthServer");

var razorPages = builder.Services.AddRazorPages(options =>
{
    options.Conventions.AuthorizeFolder("/App");
    options.Conventions.AuthorizePage("/App/Users", Roles.OrganizationAdminPolicy);
    options.Conventions.AuthorizePage("/App/Domains", Roles.OrganizationAdminPolicy);
    options.Conventions.AuthorizePage("/CreateOrganization");
});

// Development: a changed .cshtml file shows on page refresh, without a restart.
if (builder.Environment.IsDevelopment())
    razorPages.AddRazorRuntimeCompilation();
builder.Services.AddControllers(); // AccountController: sign-in actions without a page.

// Sign-in through the auth server.
builder.Services.AddAuthentication(options =>
    {
        options.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
        options.DefaultChallengeScheme = OpenIdConnectDefaults.AuthenticationScheme;
    })
    // Own cookie name, so it does not mix with the auth server's cookie on localhost.
    .AddCookie(options =>
    {
        options.Cookie.Name = "RazorPagesDemo.Auth";

        // After a restart of the demo, everyone signs in again.
        options.Events.OnValidatePrincipal = async context =>
        {
            if (context.Principal?.FindFirst(StartupId.ClaimType)?.Value != StartupId.Value)
            {
                context.RejectPrincipal();
                await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            }
        };
    })
    .AddOpenIdConnect(options =>
    {
        options.Authority = authServer["Authority"];
        options.RequireHttpsMetadata = false; // The auth server runs on http in development.
        options.ClientId = authServer["WebClientId"];
        options.ClientSecret = authServer["WebClientSecret"];
        options.CallbackPath = "/signin-oidc"; // The auth server returns here after sign-in. Registered as the client's redirect URI.
        options.ResponseType = "code"; // Use authorization code flow
        options.UsePkce = true; // Use pkce
        options.Scope.Clear();
        options.Scope.Add("openid");
        options.Scope.Add("profile");
        options.Scope.Add("email");
        options.Scope.Add("offline_access"); // A refresh token, used for the organization switch (AccountController).
        options.SaveTokens = true; // Keeps the tokens in the sign-in cookie.
        options.MapInboundClaims = false;
        options.GetClaimsFromUserInfoEndpoint = true; // The user's organizations come from connect/userinfo.
        options.ClaimActions.MapJsonKey("organizations", "organizations"); // One claim per organization: {"id":...,"name":...}
        options.TokenValidationParameters.NameClaimType = "email";
        options.TokenValidationParameters.RoleClaimType = "role";

        // Sends the chosen organization (sign-in again, AccountController) and the invited email to the auth server.
        options.Events.OnRedirectToIdentityProvider = context =>
        {
            if (context.Properties.Items.TryGetValue(AccountController.OrganizationParameter, out var organizationId))
                context.ProtocolMessage.SetParameter(AccountController.OrganizationParameter, organizationId);
            if (context.Properties.Items.TryGetValue(AccountController.LoginHintParameter, out var loginHint))
                context.ProtocolMessage.LoginHint = loginHint;
            return Task.CompletedTask;
        };

        // Marks the sign-in with this run of the demo.
        options.Events.OnTokenValidated = context =>
        {
            (context.Principal?.Identity as ClaimsIdentity)?.AddClaim(new Claim(StartupId.ClaimType, StartupId.Value));
            return Task.CompletedTask;
        };

        // A failed sign-in is shown on the front page.
        options.Events.OnRemoteFailure = context =>
        {
            context.Response.Redirect("/?error=" + Uri.EscapeDataString(context.Failure?.Message ?? "Kirjautuminen epäonnistui."));
            context.HandleResponse();
            return Task.CompletedTask;
        };
    });

builder.Services.AddAuthorizationBuilder()
    .AddPolicy(Roles.OrganizationAdminPolicy, policy => policy.RequireRole(Roles.OrganizationAdmin));

builder.Services.AddHttpClient<AuthServerApi>(client =>
    client.BaseAddress = new Uri(authServer["Authority"]!));

builder.Services.AddSingleton(new OrganizationStore(Path.Combine(builder.Environment.ContentRootPath, "data", "organizations.json")));

var app = builder.Build();

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();
app.UseAuthentication();

// A user without an organization is sent to create one.
app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/App")
        && context.User.Identity?.IsAuthenticated == true
        && context.User.FindOrganizationId() is null)
    {
        context.Response.Redirect("/CreateOrganization");
        return;
    }

    await next();
});

app.UseAuthorization();
app.MapRazorPages();
app.MapControllers();

app.Run();
