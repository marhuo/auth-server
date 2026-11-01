namespace AuthServer.Web.Controllers.Api.Dto;

public class OrganizationCreateResponse
{
    public required Guid OrganizationId { get; init; }
    public required Guid UserId { get; init; }

    // Generated from the organization name.
    public required string Slug { get; init; }
}
