namespace AuthServer.Application.Organizations.Messages;

public class OrganizationUpdateRequest
{
    public required Guid Id { get; init; }
    public required string Name { get; init; }
    public required string Slug { get; init; }
}
