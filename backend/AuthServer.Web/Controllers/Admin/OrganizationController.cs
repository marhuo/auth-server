using AuthServer.Application.Common.Messages;
using AuthServer.Application.Organizations.Messages;
using AuthServer.Application.Organizations.Services;
using Microsoft.AspNetCore.Mvc;

namespace AuthServer.Web.Controllers.Admin;

[Route("api/admin/organization")]
public class OrganizationController(OrganizationService service, OrganizationDomainService domainService) : AdminControllerBase
{
    [HttpGet("{id:guid}/domain")]
    public Task<List<OrganizationDomainDto>> GetDomains(Guid id) =>
        domainService.GetByOrganizationIdAsync(id);

    [HttpPost("domain")]
    public async Task<ActionResult<OrganizationDomainDto>> CreateDomain([FromBody] OrganizationDomainCreateRequest request)
    {
        var domain = await domainService.CreateAsync(request);
        return StatusCode(StatusCodes.Status201Created, domain);
    }

    // Reads the domain's DNS. Fails with an error if the TXT record is not there yet.
    [HttpPost("{id:guid}/domain/{domainId:guid}/verify")]
    public Task<OrganizationDomainDto> VerifyDomain(Guid id, Guid domainId) =>
        domainService.VerifyAsync(id, domainId);

    [HttpDelete("{id:guid}/domain/{domainId:guid}")]
    public async Task<IActionResult> DeleteDomain(Guid id, Guid domainId)
    {
        await domainService.DeleteAsync(id, domainId);
        return NoContent();
    }

    [HttpGet]
    public Task<KeysetPagedListDto<OrganizationDto>> GetPagedList([FromQuery] KeysetPagedListRequest request) =>
        service.GetPagedListAsync(request);

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<OrganizationDto>> GetById(Guid id)
    {
        var organization = await service.GetByIdAsync(id);
        return organization is null ? NotFound() : organization;
    }

    [HttpPost("by-ids")]
    public Task<List<OrganizationDto>> GetByIds([FromBody] Guid[] ids) =>
        service.GetByIdsAsync(ids);

    [HttpPost]
    public async Task<ActionResult<Guid>> Create([FromBody] OrganizationCreateRequest request)
    {
        var id = await service.CreateAsync(request);
        return CreatedAtAction(nameof(GetById), new { id }, id);
    }

    [HttpPut]
    public async Task<IActionResult> Update([FromBody] OrganizationUpdateRequest request)
    {
        await service.UpdateAsync(request);
        return NoContent();
    }

    [HttpPost("suspend")]
    public async Task<IActionResult> Suspend([FromBody] OrganizationSuspendRequest request)
    {
        await service.SuspendAsync(request);
        return NoContent();
    }

    [HttpPost("{id:guid}/unsuspend")]
    public async Task<IActionResult> Unsuspend(Guid id)
    {
        await service.UnsuspendAsync(id);
        return NoContent();
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id)
    {
        await service.DeleteAsync(id);
        return NoContent();
    }
}
