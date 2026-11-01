using AuthServer.Application.Common.Messages;

namespace AuthServer.Application.Scopes.Messages;

public class ScopePagedListRequest : KeysetPagedListRequest
{
    public Guid? ResourceServerId { get; init; }
}
