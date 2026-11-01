namespace AuthServer.Infrastructure.Persistence.Ef;

public class UserRoleEntity
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public virtual UserEntity User { get; set; } = null!;
    public Guid RoleId { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public virtual RoleEntity Role { get; set; } = null!;
    public Guid? OrganizationId { get; set; }
    public virtual OrganizationEntity? Organization { get; set; }
}

