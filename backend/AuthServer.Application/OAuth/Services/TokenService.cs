using AuthServer.Domain.Clients;
using AuthServer.Domain.Common;
using AuthServer.Domain.OAuth;
using AuthServer.Domain.ResourceServers;
using AuthServer.Domain.Roles;
using AuthServer.Domain.Scopes;
using AuthServer.Domain.Users;
using Microsoft.Extensions.Options;

namespace AuthServer.Application.OAuth.Services;

// Issues access, ID and refresh tokens, and rotates refresh tokens.
public class TokenService(
    IUserRepository users,
    IRoleRepository roleRepository,
    IScopeRepository scopes,
    IResourceServerRepository resourceServers,
    IRefreshTokenRepository refreshTokens,
    ITokenSigner signer,
    ISigningKeyManager signingKeys,
    IOptions<AuthTokenOptions> options,
    TimeProvider timeProvider)
{
    private AuthTokenOptions Options => options.Value;

    // userId is null for client credentials (the client itself is the subject).
    public async Task<string> CreateAccessTokenAsync(Client client, Guid? userId, Guid? organizationId, IReadOnlyCollection<string> scopeNames)
    {
        var scopeList = scopeNames.ToList();
        var audiences = await GetAudiencesAsync(scopeList);

        var claims = new Dictionary<string, object>
        {
            ["sub"] = userId?.ToString() ?? client.ClientId,
            ["client_id"] = client.ClientId,
            ["scope"] = string.Join(' ', scopeList),
            ["jti"] = Guid.CreateVersion7().ToString("N")
        };

        if (audiences.Count > 0)
        {
            claims["aud"] = audiences.Count == 1 ? audiences[0] : audiences.ToArray();
        }

        if (organizationId is { } organization)
        {
            claims["org_id"] = organization.ToString();

            if (userId is { } id)
            {
                var user = await users.GetByIdAsync(id)
                    ?? throw new InvalidOperationException($"User {id} was not found when creating an access token.");

                var roles = await GetOrganizationRoleNamesAsync(user, organization);
                if (roles.Length > 0)
                {
                    claims["role"] = roles;
                }
            }
        }

        var now = timeProvider.GetUtcNow();

        return await signer.SignAsync(new JwtContent(
            Options.Issuer, Audience: null, TokenType: "at+jwt", claims, now, now + client.AccessTokenLifetime));
    }

    // A null organizationId (the user has no organization in the client's target yet) gives a token without
    // org_id and roles.
    public async Task<string> CreateIdTokenAsync(Client client, Guid userId, Guid? organizationId, IReadOnlyCollection<string> scopeNames, string? nonce)
    {
        var lifetime = client.IdTokenLifetime
            ?? throw new InvalidOperationException($"Client {client.ClientId} does not get ID tokens.");

        var user = await users.GetByIdAsync(userId)
            ?? throw new InvalidOperationException($"User {userId} was not found when creating an ID token.");

        var claims = new Dictionary<string, object>
        {
            ["sub"] = user.Id.ToString()
        };

        if (organizationId is { } organization)
        {
            claims["org_id"] = organization.ToString();

            var roles = await GetOrganizationRoleNamesAsync(user, organization);
            if (roles.Length > 0)
            {
                claims["role"] = roles;
            }
        }

        if (!string.IsNullOrEmpty(nonce))
        {
            claims["nonce"] = nonce;
        }

        if (scopeNames.Contains("profile"))
        {
            // There is no separate name: the email is the login identifier and the display name.
            claims["name"] = user.Email;
            claims["preferred_username"] = user.Email;
        }

        if (scopeNames.Contains("email"))
        {
            claims["email"] = user.Email;
        }

        var now = timeProvider.GetUtcNow();

        return await signer.SignAsync(new JwtContent(
            Options.Issuer, client.ClientId, TokenType: null, claims, now, now + lifetime));
    }

    // A null familyId starts a new family (a new sign-in). Returns the raw token.
    public async Task<string> CreateRefreshTokenAsync(Client client, Guid userId, Guid? organizationId, IEnumerable<string> scopeNames, Guid? familyId)
    {
        var lifetime = client.RefreshTokenLifetime
            ?? throw new InvalidOperationException($"Client {client.ClientId} does not get refresh tokens.");

        var (token, rawToken) = RefreshToken.Create(
            clientId: client.Id,
            userId: userId,
            organizationId: organizationId,
            scopes: scopeNames,
            familyId: familyId,
            lifetime: lifetime,
            now: timeProvider.GetUtcNow());

        await refreshTokens.CreateAsync(token);
        return rawToken;
    }

    // Exchanges the refresh token: marks it exchanged and returns it, so that the caller can
    // issue a new token in the same family. Returns null if the token is not valid. Reuse of an
    // already exchanged token revokes the whole family.
    // Documented exception: returns a domain object (see CLAUDE.md).
    public async Task<RefreshToken?> RenewRefreshTokenAsync(string rawToken, Guid clientId, IReadOnlyCollection<string> requestedScopes)
    {
        var now = timeProvider.GetUtcNow();
        var token = await refreshTokens.GetByHashAsync(OpaqueToken.Hash(rawToken));

        if (token is null || token.ClientId != clientId)
            return null;

        // A new refresh token has already been granted: the token has leaked.
        if (token.IsExchanged)
        {
            await refreshTokens.RevokeFamilyAsync(token.FamilyId, now);
            return null;
        }

        if (!token.CanBeRenewed(requestedScopes, now))
            return null;

        // Another request exchanged the token after it was read.
        if (!await refreshTokens.TryMarkExchangedAsync(token.Id, now))
        {
            await refreshTokens.RevokeFamilyAsync(token.FamilyId, now);
            return null;
        }

        return token;
    }

    // The client's refresh token without exchanging it, or null. For checks before the exchange.
    public async Task<RefreshToken?> FindRefreshTokenAsync(string rawToken, Guid clientId)
    {
        var token = await refreshTokens.GetByHashAsync(OpaqueToken.Hash(rawToken));
        return token?.ClientId == clientId ? token : null;
    }

    public Task RevokeFamilyAsync(Guid familyId) =>
        refreshTokens.RevokeFamilyAsync(familyId, timeProvider.GetUtcNow());

    // The client id (aud) of an ID token this server issued, or null if the token is not valid. An expired
    // token is accepted: a sign-out may come long after the sign-in.
    public async Task<string?> GetIdTokenClientIdAsync(string idToken)
    {
        var claims = await signer.ReadSignedAsync(idToken, Options.Issuer);
        return claims?.GetValueOrDefault("aud");
    }

    // JSON Web Key Set of the signing keys (/.well-known/jwks.json).
    public async Task<object> GetJwksAsync() =>
        new { keys = await signingKeys.GetPublicJwksAsync() };

    // Audiences of the resource servers the scopes belong to (the aud claim). Global scopes have none.
    private async Task<List<string>> GetAudiencesAsync(IReadOnlyCollection<string> scopeNames)
    {
        var resourceServerIds = (await scopes.GetByNamesAsync(scopeNames))
            .Where(s => s.ResourceServerId is not null)
            .Select(s => s.ResourceServerId!.Value)
            .ToList();

        var list = await resourceServers.GetByIdsAsync(resourceServerIds);
        return list.Select(rs => rs.Audience).ToList();
    }

    // The names of the user's roles in the organization (the role claim).
    private async Task<string[]> GetOrganizationRoleNamesAsync(User user, Guid organizationId)
    {
        var roleIds = user.Roles.Where(r => r.OrganizationId == organizationId).Select(r => r.RoleId).ToList();
        if (roleIds.Count == 0)
            return [];

        var roles = await roleRepository.GetByIdsAsync(roleIds);
        return roles.Select(r => r.Name).ToArray();
    }
}
