namespace AuthServer.Domain.Users;

public class UserPagedListQuery : KeysetPagedListQuery
{
    public Guid? TenantId { get; init; }
}
