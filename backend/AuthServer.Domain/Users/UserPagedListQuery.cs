namespace AuthServer.Domain.Users;

public class UserPagedListQuery : KeysetPagedListQuery
{
    public Guid? OrganizationId { get; init; }
}
