using AuthServer.Domain.Organizations;

namespace AuthServer.Application.Organizations.Messages;

public class OrganizationDto
{
    public required Guid Id { get; init; }
    public required string Name { get; init; }
    public required string Slug { get; init; }
    public required DateTimeOffset? SuspendedAt { get; init; }
    public required string? SuspensionReason { get; init; }

    // Null: nobody has signed in to the organization, so it can be deleted.
    public required DateTimeOffset? FirstSignInAt { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }

    public static OrganizationDto ToDto(Organization organization) => new()
    {
        Id = organization.Id,
        Name = organization.Name,
        Slug = organization.Slug,
        SuspendedAt = organization.SuspendedAt,
        SuspensionReason = organization.SuspensionReason,
        FirstSignInAt = organization.FirstSignInAt,
        CreatedAt = organization.CreatedAt
    };
}
