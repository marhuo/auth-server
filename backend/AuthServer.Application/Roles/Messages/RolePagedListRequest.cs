using AuthServer.Application.Common.Messages;

namespace AuthServer.Application.Roles.Messages;

public class RolePagedListRequest : KeysetPagedListRequest
{
    public Guid? ResourceServerId { get; init; }
}
