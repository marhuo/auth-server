//AuthDbContext.cs
namespace AuthServer.Infrastructure.Persistence;

using AuthServer.Domain.Clients;
using AuthServer.Domain.ResourceServers;
using AuthServer.Domain.Roles;
using AuthServer.Domain.Scopes;
using AuthServer.Domain.Organizations;
using AuthServer.Domain.Users;
using AuthServer.Infrastructure.Persistence.Ef;
using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

public class AuthDbContext(DbContextOptions<AuthDbContext> options) : DbContext(options), IDataProtectionKeyContext
{
    public const string RoleNameIndex = "ix_roles_name";
    public const string ResourceServerAudienceIndex = "ix_resource_servers_audience";
    public const string ScopeNameIndex = "ix_scopes_name";
    public const string ClientIdIndex = "ix_clients_client_id";
    public const string OrganizationSlugIndex = "ix_organizations_slug";
    public const string UserNormalizedEmailIndex = "ix_users_normalized_email";
    public const string OrganizationDomainVerifiedNameIndex = "ix_organization_domains_verified_name";

    public DbSet<OrganizationEntity> Organizations => Set<OrganizationEntity>();
    public DbSet<UserEntity> Users => Set<UserEntity>();
    public DbSet<ResourceServerEntity> ResourceServers => Set<ResourceServerEntity>();
    public DbSet<RoleEntity> Roles => Set<RoleEntity>();
    public DbSet<UserRoleEntity> UserRoles => Set<UserRoleEntity>();
    public DbSet<UserExternalIdEntity> UserExternalIds => Set<UserExternalIdEntity>();
    public DbSet<ClientEntity> Clients => Set<ClientEntity>();
    public DbSet<ScopeEntity> Scopes => Set<ScopeEntity>();
    public DbSet<AuthorizationCodeEntity> AuthorizationCodes => Set<AuthorizationCodeEntity>();
    public DbSet<RefreshTokenEntity> RefreshTokens => Set<RefreshTokenEntity>();
    public DbSet<SigningKeyEntity> SigningKeys => Set<SigningKeyEntity>();
    public DbSet<SignInCodeEntity> SignInCodes => Set<SignInCodeEntity>();
    public DbSet<OrganizationDomainEntity> OrganizationDomains => Set<OrganizationDomainEntity>();
    // ASP.NET Data Protection keys (Program.cs: PersistKeysToDbContext).
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.HasPostgresExtension("pg_trgm");
        modelBuilder.Entity<OrganizationEntity>(b =>
        {
            b.ToTable("organizations");
            b.HasKey(e => e.Id);

            b.Property(e => e.Name).HasMaxLength(Organization.MaxNameLength);
            b.Property(e => e.Slug).HasMaxLength(Organization.MaxSlugLength);
            b.Property(e => e.SuspensionReason).HasMaxLength(Organization.MaxSuspensionReasonLength);

            b.HasIndex(e => e.Slug, OrganizationSlugIndex).IsUnique();

            // Not unique: the name is a display name. The index serves sorting by name.
            b.HasIndex(e => e.NormalizedName, "ix_organizations_normalized_name");

            b.HasIndex(e => e.NormalizedName, "ix_organizations_normalized_name_trgm")
                .HasMethod("gin")
                .HasOperators("gin_trgm_ops");

            // Finding unused organizations to delete (OrganizationRepository.DeleteUnusedAsync).
            b.HasIndex(e => e.CreatedAt, "ix_organizations_unused_created_at").HasFilter("first_sign_in_at IS NULL");

            b.HasMany(e => e.UserRoles).WithOne(e => e.Organization).HasForeignKey(e => e.OrganizationId);
        });

        modelBuilder.Entity<ResourceServerEntity>(b =>
        {
            b.ToTable("resource_servers", t =>
                t.HasCheckConstraint("ck_resource_servers_audience_lowercase", "audience = lower(audience)"));
            b.HasKey(e => e.Id);

            b.Property(e => e.Audience).HasMaxLength(ResourceServer.MaxAudienceLength);
            b.Property(e => e.DisplayName).HasMaxLength(ResourceServer.MaxDisplayNameLength);

            b.HasIndex(e => e.Audience, ResourceServerAudienceIndex)
                .IsUnique();

            b.HasIndex(e => e.Audience, "ix_resource_servers_audience_trgm")
                .HasMethod("gin")
                .HasOperators("gin_trgm_ops");

            b.HasIndex(e => e.DisplayName, "ix_resource_servers_display_name");

            b.HasMany(e => e.Scopes).WithOne(e => e.ResourceServer).HasForeignKey(e => e.ResourceServerId);
            b.HasMany(e => e.Roles).WithOne(e => e.ResourceServer).HasForeignKey(e => e.ResourceServerId);
            b.HasMany(e => e.Clients).WithOne(e => e.TargetResourceServer).HasForeignKey(e => e.TargetResourceServerId);
        });

        modelBuilder.Entity<UserEntity>(b =>
        {
            b.ToTable("users");
            b.HasKey(e => e.Id);

            b.Property(e => e.Email).HasMaxLength(User.MaxEmailLength);
            b.Property(e => e.NormalizedEmail).HasMaxLength(User.MaxEmailLength);

            // Uniqueness, exact lookups (login) and list order.
            b.HasIndex(e => e.NormalizedEmail, UserNormalizedEmailIndex).IsUnique();

            // Substring search (ILIKE '%text%')
            b.HasIndex(e => e.NormalizedEmail, "ix_users_normalized_email_trgm")
                .HasMethod("gin")
                .HasOperators("gin_trgm_ops");

            // Finding never-activated users to delete (UserRepository.DeleteUnusedInvitedAsync).
            b.HasIndex(e => new { e.Status, e.CreatedAt }, "ix_users_status_created_at");

            b.HasMany(e => e.UserRoles).WithOne(e => e.User).HasForeignKey(e => e.UserId);
            b.HasMany(e => e.ExternalIds).WithOne().HasForeignKey(e => e.UserId);
        });

        modelBuilder.Entity<UserExternalIdEntity>(b =>
        {
            b.ToTable("user_external_ids");
            b.HasKey(e => e.Id);
            b.Property(e => e.Provider).HasMaxLength(50);
            b.Property(e => e.ProviderUserId).HasMaxLength(255);

            // One account of a service belongs to one user.
            b.HasIndex(e => new { e.Provider, e.ProviderUserId }, "ix_user_external_ids_provider_user").IsUnique();
            b.HasIndex(e => e.UserId);
        });

        modelBuilder.Entity<RoleEntity>(b =>
        {
            b.ToTable("roles", t =>
                t.HasCheckConstraint("ck_roles_name_lowercase", "name = lower(name)"));
            b.HasKey(e => e.Id);

            b.Property(e => e.Name).HasMaxLength(Role.MaxNameLength);
            b.Property(e => e.Description).HasMaxLength(Role.MaxDescriptionLength);

            b.HasIndex(e => e.Name, RoleNameIndex).IsUnique();

            b.HasIndex(e => e.ResourceServerId, "ix_roles_resource_server_id");

            b.HasIndex(e => e.Name, "ix_roles_name_trgm")
                .HasMethod("gin")
                .HasOperators("gin_trgm_ops");

            b.HasIndex(e => e.Description, "ix_roles_description_trgm")
                .HasMethod("gin")
                .HasOperators("gin_trgm_ops");

            b.HasMany(e => e.UserRoles).WithOne(e => e.Role).HasForeignKey(e => e.RoleId);
        });

        modelBuilder.Entity<UserRoleEntity>(b =>
        {
            b.ToTable("user_roles");
            b.HasKey(e => e.Id);
            b.HasIndex(e => new { e.UserId, e.RoleId, e.OrganizationId }).IsUnique().HasFilter("organization_id IS NOT NULL");
            b.HasIndex(e => new { e.UserId, e.RoleId }).IsUnique().HasFilter("organization_id IS NULL");

            // Users of an organization (UserRepository: users with a role in the organization). Replaces EF's automatic
            // foreign key index on organization_id.
            b.HasIndex(e => new { e.OrganizationId, e.UserId }, "ix_user_roles_organization_id_user_id");
            b.HasOne(e => e.User).WithMany(e => e.UserRoles).HasForeignKey(e => e.UserId);
            b.HasOne(e => e.Role).WithMany(e => e.UserRoles).HasForeignKey(e => e.RoleId);
            b.HasOne(e => e.Organization).WithMany(e => e.UserRoles).HasForeignKey(e => e.OrganizationId);
        });


        modelBuilder.Entity<ClientEntity>(b =>
        {
            b.ToTable("clients");
            b.HasKey(e => e.Id);

            b.Property(e => e.ClientId).HasMaxLength(Client.MaxClientIdLength);
            b.Property(e => e.DisplayName).HasMaxLength(Client.MaxDisplayNameLength);

            b.HasIndex(e => e.ClientId, ClientIdIndex).IsUnique();

            b.HasIndex(e => e.ClientId, "ix_clients_client_id_trgm")
                .HasMethod("gin")
                .HasOperators("gin_trgm_ops");

            b.HasIndex(e => e.DisplayName, "ix_clients_display_name_trgm")
                .HasMethod("gin")
                .HasOperators("gin_trgm_ops");

            b.HasIndex(e => e.TargetResourceServerId, "ix_clients_target_resource_server_id");

            b.HasOne(e => e.Organization).WithMany(t => t.Clients).HasForeignKey(e => e.OrganizationId);
        });

        modelBuilder.Entity<ScopeEntity>(b =>
        {
            b.ToTable("scopes", t =>
                t.HasCheckConstraint("ck_scopes_name_lowercase", "name = lower(name)"));
            b.HasKey(e => e.Id);

            b.Property(e => e.Name).HasMaxLength(Scope.MaxNameLength);
            b.Property(e => e.DisplayName).HasMaxLength(Scope.MaxDisplayNameLength);

            b.HasIndex(e => e.Name, ScopeNameIndex).IsUnique();

            b.HasIndex(e => e.ResourceServerId, "ix_scopes_resource_server_id");

            b.HasIndex(e => e.Name, "ix_scopes_name_trgm")
                .HasMethod("gin")
                .HasOperators("gin_trgm_ops");

            b.HasIndex(e => e.DisplayName, "ix_scopes_display_name_trgm")
                .HasMethod("gin")
                .HasOperators("gin_trgm_ops");
        });

        modelBuilder.Entity<AuthorizationCodeEntity>(b =>
        {
            b.ToTable("authorization_codes");
            b.HasKey(e => e.Id);
            b.HasIndex(e => e.CodeHash).IsUnique();
            b.HasIndex(e => e.ExpiresAt);
            b.HasOne(e => e.Client).WithMany().HasForeignKey(e => e.ClientId);
            b.HasOne(e => e.User).WithMany().HasForeignKey(e => e.UserId);
        });

        modelBuilder.Entity<RefreshTokenEntity>(b =>
        {
            b.ToTable("refresh_tokens");
            b.HasKey(e => e.Id);
            b.HasIndex(e => e.TokenHash).IsUnique();
            b.HasIndex(e => e.FamilyId);
            b.HasIndex(e => e.ExpiresAt);
            b.HasOne(e => e.Client).WithMany().HasForeignKey(e => e.ClientId);
            b.HasOne(e => e.User).WithMany().HasForeignKey(e => e.UserId);
        });

        modelBuilder.Entity<SigningKeyEntity>(b =>
        {
            b.ToTable("signing_keys");
            b.HasKey(e => e.Id);
            b.HasIndex(e => e.KeyId).IsUnique();
            b.HasIndex(e => e.IsActive).IsUnique().HasFilter("is_active = true");
        });

        // No foreign key to users: a code is sent before the user exists.
        modelBuilder.Entity<SignInCodeEntity>(b =>
        {
            b.ToTable("sign_in_codes");
            b.HasKey(e => e.Id);

            b.Property(e => e.NormalizedEmail).HasMaxLength(User.MaxEmailLength);

            b.HasIndex(e => new { e.NormalizedEmail, e.CreatedAt });
            b.HasIndex(e => e.ExpiresAt);
        });

        modelBuilder.Entity<OrganizationDomainEntity>(b =>
        {
            b.ToTable("organization_domains");
            b.HasKey(e => e.Id);

            b.Property(e => e.Name).HasMaxLength(OrganizationDomain.MaxNameLength);

            b.HasIndex(e => new { e.OrganizationId, e.Name }, "ix_organization_domains_organization_id_name")
                .IsUnique();

            // A domain is verified for one organization at a time.
            b.HasIndex(e => e.Name, OrganizationDomainVerifiedNameIndex)
                .IsUnique()
                .HasFilter("verified_at IS NOT NULL");

            b.HasOne<OrganizationEntity>().WithMany().HasForeignKey(e => e.OrganizationId);
        });

        foreach (var fk in modelBuilder.Model.GetEntityTypes().SelectMany(e => e.GetForeignKeys()))
        {
            fk.DeleteBehavior = DeleteBehavior.Restrict;
        }
    }
}

