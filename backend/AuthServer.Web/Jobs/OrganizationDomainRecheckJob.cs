using AuthServer.Application.Organizations.Services;
using Hangfire;

namespace AuthServer.Web.Jobs;

// Removes the verification of domains whose TXT record has disappeared. Scheduled in HangfireSetup.
public class OrganizationDomainRecheckJob(OrganizationDomainService domainService, ILogger<OrganizationDomainRecheckJob> logger)
{
    public const string JobId = "organization-domain-recheck";

    [DisableConcurrentExecution(timeoutInSeconds: 60)]
    public async Task RunAsync()
    {
        var unverifiedCount = await domainService.RecheckVerifiedAsync();
        logger.LogInformation("{Count} domains lost their verification", unverifiedCount);
    }
}
