namespace AuthServer.Application.Organizations.Messages;

public class OrganizationSuspendRequest
{
    public required Guid Id { get; init; }
    public required string SuspensionReason { get; init; }
}
