namespace AuthServer.Application.Organizations.Messages;

public class OrganizationDomainCreateRequest
{
    public required Guid OrganizationId { get; init; }

    // E.g. "acme.fi".
    public required string Name { get; init; }
}
