namespace AuthServer.Web.Controllers.Api.Dto;

public class OrganizationDomainCreateRequest
{
    // E.g. "acme.fi".
    public required string Name { get; init; }
}
