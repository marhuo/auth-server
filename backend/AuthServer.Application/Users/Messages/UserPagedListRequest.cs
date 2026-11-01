using AuthServer.Application.Common.Messages;

namespace AuthServer.Application.Users.Messages;

public class UserPagedListRequest : KeysetPagedListRequest
{
    public required Guid? OrganizationId { get; init; }
}
