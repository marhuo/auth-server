using AuthServer.Domain.Organizations;

namespace AuthServer.Infrastructure.Persistence.Ef;

public class OrganizationEntity
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public string NormalizedName { get; set; } = "";

    // Short url-friendly name.
    public string Slug { get; set; } = "";

    public DateTimeOffset? SuspendedAt { get; set; }
    public string? SuspensionReason { get; set; }
    public DateTimeOffset? FirstSignInAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public virtual List<UserRoleEntity> UserRoles { get; set; } = [];
    public virtual List<ClientEntity> Clients { get; set; } = [];

    public static OrganizationEntity FromDomain(Organization organization)
    {
        var entity = new OrganizationEntity { Id = organization.Id, CreatedAt = organization.CreatedAt };
        entity.UpdateFrom(organization);
        return entity;
    }

    public void UpdateFrom(Organization organization)
    {
        Name = organization.Name;
        NormalizedName = organization.NormalizedName;
        Slug = organization.Slug;
        SuspendedAt = organization.SuspendedAt;
        SuspensionReason = organization.SuspensionReason;
        FirstSignInAt = organization.FirstSignInAt;
    }

    public Organization ToDomain() => new(
        id: Id,
        name: Name,
        normalizedName: NormalizedName,
        slug: Slug,
        suspendedAt: SuspendedAt,
        suspensionReason: SuspensionReason,
        firstSignInAt: FirstSignInAt,
        createdAt: CreatedAt);
}
