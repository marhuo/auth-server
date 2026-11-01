namespace AuthServer.Domain.Users;

// A role assigned to a user. OrganizationId is null for auth server roles and set for organization roles.
public sealed record UserRole(Guid RoleId, Guid? OrganizationId, DateTimeOffset CreatedAt);
