namespace AuthServer.Domain.Roles;

public class RolePagedListQuery : KeysetPagedListQuery
{
    public Guid? ResourceServerId { get; init; }
}
