using AuthServer.Application.Common.Messages;
using AuthServer.Application.Users.Messages;
using AuthServer.Domain.Clients;
using AuthServer.Domain.Common;
using AuthServer.Domain.OAuth;
using AuthServer.Domain.ResourceServers;
using AuthServer.Domain.Roles;
using AuthServer.Domain.Organizations;
using AuthServer.Domain.Users;

namespace AuthServer.Application.Users.Services;

public class UserService(
    IUserRepository users,
    IRoleRepository roles,
    IResourceServerRepository resourceServers,
    IClientRepository clients,
    IOrganizationRepository organizations,
    IRefreshTokenRepository refreshTokens,
    UserValidator validator,
    IUserEmailSender emailSender,
    TimeProvider timeProvider)
{
    public async Task<UserDto?> GetByIdAsync(Guid id)
    {
        var user = await users.GetByIdAsync(id);
        return user is null ? null : UserDto.ToDto(user);
    }

    public async Task<List<UserDto>> GetByIdsAsync(IReadOnlyCollection<Guid> ids)
    {
        var list = await users.GetByIdsAsync(ids);
        return list.Select(UserDto.ToDto).ToList();
    }

    public async Task<KeysetPagedListDto<UserDto>> GetPagedListAsync(UserPagedListRequest request)
    {
        var pagedList = await users.GetPagedListAsync(new UserPagedListQuery
        {
            After = request.After,
            PageSize = request.PageSize,
            SearchTerm = request.SearchTerm,
            OrganizationId = request.OrganizationId
        });

        return pagedList.ToDto(UserDto.ToDto);
    }

    // Creates the user if the email is unknown, adds the roles, and sends an invitation email when the
    // user has not signed in yet. Returns the id of the user, existing or new.
    public async Task<Guid> InviteAsync(UserInviteRequest request)
    {
        await validator.ValidateInviteAsync(request);

        var now = timeProvider.GetUtcNow();
        var user = await users.GetByNormalizedEmailAsync(User.NormalizeEmail(request.Email));
        var isNew = user is null;

        if (user is null)
        {
            await validator.ValidateEmailNotTakenAsync(request.Email);
            user = User.CreateInvited(
                email: request.Email,
                now: now);
        }

        foreach (var role in request.UserRoles)
            user.AddRole(role.RoleId, role.OrganizationId, now);

        if (isNew)
            await users.CreateAsync(user);
        else
            await users.UpdateAsync(user);

        if (user.Status == UserStatuses.Invited)
        {
            var organizationId = request.UserRoles.Select(r => r.OrganizationId).FirstOrDefault(id => id is not null);
            await SendInvitationAsync(
                user, organizationId, request.ClientId, EmailLanguages.FromCode(request.Language));
        }

        return user.Id;
    }

    // Sends the invitation email again to a user who has not signed in yet, e.g. when the first email
    // went to spam.
    public async Task ResendInviteAsync(Guid id)
    {
        var user = await LoadAsync(id, nameof(id));

        validator.ValidateResendInvite(user);

        var organizationId = user.Roles.Select(r => r.OrganizationId).FirstOrDefault(id => id is not null);
        await SendInvitationAsync(user, organizationId, clientId: null, EmailLanguage.Fi);
    }

    // The email names the organization the user joins, if any. It links to the app's sign-in
    // page (InitiateLoginUri) when the client is known, otherwise to the auth server's sign-in page.
    private async Task SendInvitationAsync(
        User user, Guid? organizationId, string? clientId, EmailLanguage language)
    {
        var client = string.IsNullOrWhiteSpace(clientId) ? null : await clients.FindActiveByClientIdAsync(clientId);
        var organization = organizationId is null ? null : await organizations.GetByIdAsync(organizationId.Value);

        await emailSender.SendInviteAsync(
            user.Email,
            appName: client?.DisplayName,
            organizationName: organization?.Name,
            appLoginUri: client?.InitiateLoginUri,
            language);
    }

    public async Task UpdateAsync(UserUpdateRequest request)
    {
        var user = await LoadAsync(request.Id, nameof(request.Id));

        await validator.ValidateUpdateAsync(user, request);

        user.SetEmail(request.Email);
        user.SetLocked(request.Locked);

        await users.UpdateAsync(user);
    }

    public async Task AddRoleAsync(AddUserRoleRequest request)
    {
        var user = await LoadAsync(request.UserId, nameof(request.UserId));

        await validator.ValidateAddRoleAsync(user, request);

        user.AddRole(request.RoleId, request.OrganizationId, timeProvider.GetUtcNow());

        await users.UpdateAsync(user);
    }

    // Users are never deleted; access is removed by removing roles. Also revokes the user's refresh
    // tokens, so new tokens contain only the remaining roles.
    public async Task RemoveRoleAsync(RemoveUserRoleRequest request)
    {
        var user = await users.GetByIdAsync(request.UserId);

        if (user is null || !user.HasRole(request.RoleId, request.OrganizationId))
            return;

        await validator.ValidateRemoveRoleAsync(user, request);

        user.RemoveRole(request.RoleId, request.OrganizationId);

        await users.UpdateAsync(user);
        await refreshTokens.RevokeRefreshTokensAsync(user.Id, timeProvider.GetUtcNow());
    }

    // Removes the user's roles of one product in one organization, e.g. when the user is removed from a
    // workspace. Other products' roles stay. Also revokes the user's refresh tokens.
    public async Task RemoveFromOrganizationAsync(UserRemoveFromOrganizationRequest request)
    {
        var user = await LoadAsync(request.UserId, nameof(request.UserId));
        var resourceServer = await resourceServers.GetByAudienceAsync(request.ResourceServerAudience)
            ?? throw new ValidationException(Errors.NotFound(
                nameof(request.ResourceServerAudience), "Resource server", "Resurssipalvelinta"));

        validator.ValidateRemoveFromOrganization(resourceServer);

        var organizationRoleIds = user.Roles.Where(r => r.OrganizationId == request.OrganizationId).Select(r => r.RoleId).ToList();
        var organizationRoles = await roles.GetByIdsAsync(organizationRoleIds);
        var roleIds = organizationRoles.Where(r => r.ResourceServerId == resourceServer.Id).Select(r => r.Id).ToList();
        if (!user.RemoveRolesInOrganization(roleIds, request.OrganizationId))
            return;

        await users.UpdateAsync(user);
        await refreshTokens.RevokeRefreshTokensAsync(user.Id, timeProvider.GetUtcNow());
    }

    // Deletes invited users who never signed in and no longer have roles.
    // Returns the number of deleted users.
    public Task<int> DeleteUnusedInvitedAsync() =>
        users.DeleteUnusedInvitedAsync(timeProvider.GetUtcNow() - User.UnusedInvitedRetention);

    private async Task<User> LoadAsync(Guid id, string key) =>
        await users.GetByIdAsync(id)
        ?? throw new ValidationException(Errors.NotFound(key, "User", "Käyttäjää"));
}
