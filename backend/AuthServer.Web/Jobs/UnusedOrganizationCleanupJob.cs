using AuthServer.Application.Organizations.Services;
using Hangfire;

namespace AuthServer.Web.Jobs;

// Deletes organizations that nothing points to. Scheduled in HangfireSetup.
public class UnusedOrganizationCleanupJob(OrganizationService organizationService, ILogger<UnusedOrganizationCleanupJob> logger)
{
    public const string JobId = "unused-organization-cleanup";

    [DisableConcurrentExecution(timeoutInSeconds: 60)]
    public async Task RunAsync()
    {
        var deletedCount = await organizationService.DeleteUnusedAsync();
        logger.LogInformation("Deleted {Count} unused organizations", deletedCount);
    }
}
