using AuthServer.Domain.Organizations;

namespace AuthServer.Application.Organizations.Messages;

public class OrganizationDomainDto
{
    public required Guid Id { get; init; }
    public required Guid OrganizationId { get; init; }
    public required string Name { get; init; }

    // The TXT record the organization adds to the domain's DNS.
    public required string TxtRecord { get; init; }

    public required DateTimeOffset? VerifiedAt { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }

    public static OrganizationDomainDto ToDto(OrganizationDomain domain) => new()
    {
        Id = domain.Id,
        OrganizationId = domain.OrganizationId,
        Name = domain.Name,
        TxtRecord = domain.TxtRecord,
        VerifiedAt = domain.VerifiedAt,
        CreatedAt = domain.CreatedAt
    };
}
