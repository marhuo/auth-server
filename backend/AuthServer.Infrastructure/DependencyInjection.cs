using AuthServer.Domain.Clients;
using AuthServer.Domain.OAuth;
using AuthServer.Domain.ResourceServers;
using AuthServer.Domain.Roles;
using AuthServer.Domain.Scopes;
using AuthServer.Domain.Organizations;
using AuthServer.Domain.Users;
using AuthServer.Infrastructure.OAuth;
using AuthServer.Infrastructure.Persistence;
using AuthServer.Infrastructure.Organizations;
using AuthServer.Infrastructure.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AuthServer.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, string connectionString)
    {
        services.AddDbContext<AuthDbContext>(options =>
        {
            options.UseNpgsql(connectionString);
            options.UseSnakeCaseNamingConvention();
        });

        // In memory only. A distributed cache (e.g. Redis) registered as IDistributedCache becomes
        // the second level without code changes.
        services.AddHybridCache();

        services.AddScoped<IRoleRepository, RoleRepository>();
        services.AddScoped<IResourceServerRepository, ResourceServerRepository>();
        services.AddScoped<IScopeRepository, ScopeRepository>();
        services.AddScoped<IClientRepository, ClientRepository>();
        services.AddScoped<IOrganizationRepository, OrganizationRepository>();
        services.AddScoped<IOrganizationDomainRepository, OrganizationDomainRepository>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<ISignInCodeRepository, SignInCodeRepository>();
        services.AddScoped<IAuthorizationCodeRepository, AuthorizationCodeRepository>();
        services.AddScoped<IRefreshTokenRepository, RefreshTokenRepository>();

        services.AddScoped<IUserEmailSender, LoggingUserEmailSender>();
        services.AddSingleton<IDnsTxtLookup, DnsTxtLookup>();

        // One instance per scope serves both interfaces.
        services.AddScoped<SigningKeyService>();
        services.AddScoped<ITokenSigner>(sp => sp.GetRequiredService<SigningKeyService>());
        services.AddScoped<ISigningKeyManager>(sp => sp.GetRequiredService<SigningKeyService>());

        return services;
    }
}
