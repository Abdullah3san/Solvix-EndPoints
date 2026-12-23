namespace Solvix.Modules.Tenancy.Api;

using Asp.Versioning;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Solvix.Modules.Tenancy.Application.Management;
using Solvix.SharedKernel.Authorization;
using Solvix.SharedKernel.Web;

[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/tenant")]
public sealed class TenantController(ITenantService tenants) : ApiControllerBase
{
    /// <summary>The tenant resolved from the caller's token.</summary>
    [HttpGet]
    [AuthenticatedOnly]
    [ProducesResponseType<TenantDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<TenantDto>> GetCurrent(CancellationToken cancellationToken) =>
        Ok(await tenants.GetCurrentAsync(cancellationToken));

    [HttpGet("overview")]
    [AuthenticatedOnly]
    [ProducesResponseType<TenantOverviewDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<TenantOverviewDto>> Overview(CancellationToken cancellationToken) =>
        Ok(await tenants.GetOverviewAsync(cancellationToken));

    [HttpPut]
    [RequirePermission(Permissions.Workspace.Manage)]
    [ProducesResponseType<TenantDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<TenantDto>> Update([FromBody] UpdateTenantRequest request, CancellationToken cancellationToken) =>
        Ok(await tenants.UpdateCurrentAsync(request, cancellationToken));
}
