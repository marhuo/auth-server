namespace AuthServer.Domain.Scopes;

public class ScopePagedListQuery : KeysetPagedListQuery
{
    public Guid? ResourceServerId { get; init; }
}
