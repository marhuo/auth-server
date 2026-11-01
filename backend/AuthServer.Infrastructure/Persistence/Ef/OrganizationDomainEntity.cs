using AuthServer.Domain.Organizations;

namespace AuthServer.Infrastructure.Persistence.Ef;

public class OrganizationDomainEntity
{
    public Guid Id { get; set; }
    public Guid OrganizationId { get; set; }
    public string Name { get; set; } = "";
    public string VerificationCode { get; set; } = "";
    public DateTimeOffset? VerifiedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }

    public static OrganizationDomainEntity FromDomain(OrganizationDomain domain)
    {
        var entity = new OrganizationDomainEntity { Id = domain.Id, CreatedAt = domain.CreatedAt };
        entity.UpdateFrom(domain);
        return entity;
    }

    public void UpdateFrom(OrganizationDomain domain)
    {
        OrganizationId = domain.OrganizationId;
        Name = domain.Name;
        VerificationCode = domain.VerificationCode;
        VerifiedAt = domain.VerifiedAt;
    }

    public OrganizationDomain ToDomain() => new(
        id: Id,
        organizationId: OrganizationId,
        name: Name,
        verificationCode: VerificationCode,
        verifiedAt: VerifiedAt,
        createdAt: CreatedAt);
}
