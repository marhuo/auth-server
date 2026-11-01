using AuthServer.Application.Organizations.Messages;
using AuthServer.Domain.Common;
using AuthServer.Domain.Organizations;

namespace AuthServer.Application.Organizations.Services;

public class OrganizationDomainService(
    IOrganizationDomainRepository domains,
    OrganizationDomainValidator validator,
    IDnsTxtLookup dns,
    TimeProvider timeProvider)
{
    public async Task<List<OrganizationDomainDto>> GetByOrganizationIdAsync(Guid organizationId)
    {
        var list = await domains.GetByOrganizationIdAsync(organizationId);
        return list.Select(OrganizationDomainDto.ToDto).ToList();
    }

    public async Task<OrganizationDomainDto> CreateAsync(OrganizationDomainCreateRequest request)
    {
        await validator.ValidateCreateAsync(request);

        var domain = OrganizationDomain.Create(
            organizationId: request.OrganizationId,
            name: request.Name,
            now: timeProvider.GetUtcNow());

        await domains.CreateAsync(domain);
        return OrganizationDomainDto.ToDto(domain);
    }

    // Verifies the domain if its DNS has the TXT record.
    public async Task<OrganizationDomainDto> VerifyAsync(Guid organizationId, Guid id)
    {
        var domain = await LoadAsync(organizationId, id);
        if (domain.IsVerified)
            return OrganizationDomainDto.ToDto(domain);

        await validator.ValidateVerifyAsync(domain);

        var txtRecords = await dns.GetTxtRecordsAsync(domain.Name)
            ?? throw new ValidationException(OrganizationDomain.DnsLookupFailedError());

        if (!domain.HasTxtRecord(txtRecords))
            throw new ValidationException(OrganizationDomain.TxtRecordNotFoundError());

        domain.MarkVerified(timeProvider.GetUtcNow());
        await domains.UpdateAsync(domain);

        return OrganizationDomainDto.ToDto(domain);
    }

    public async Task DeleteAsync(Guid organizationId, Guid id)
    {
        var domain = await LoadAsync(organizationId, id);

        await domains.DeleteAsync(domain.Id);
    }

    // Checks that the verified domains still have their TXT record. Returns the number of domains that
    // lost their verification. A failed lookup changes nothing.
    public async Task<int> RecheckVerifiedAsync()
    {
        const int batchSize = 100;
        var unverifiedCount = 0;
        Guid? afterId = null;

        while (true)
        {
            var batch = await domains.GetVerifiedBatchAsync(afterId, batchSize);
            if (batch.Count == 0)
                return unverifiedCount;

            foreach (var domain in batch)
            {
                var txtRecords = await dns.GetTxtRecordsAsync(domain.Name);
                if (txtRecords is null || domain.HasTxtRecord(txtRecords))
                    continue;

                domain.MarkUnverified();
                await domains.UpdateAsync(domain);
                unverifiedCount++;
            }

            afterId = batch[^1].Id;
        }
    }

    private async Task<OrganizationDomain> LoadAsync(Guid organizationId, Guid id)
    {
        var domain = await domains.GetByIdAsync(id);
        return domain is not null && domain.OrganizationId == organizationId
            ? domain
            : throw new ValidationException(Errors.NotFound(nameof(id), "Domain", "Domainia"));
    }
}
