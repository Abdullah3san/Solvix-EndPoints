namespace Solvix.Modules.Tenancy.Api;

using Asp.Versioning;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Solvix.Modules.Tenancy.Application.Management;
using Solvix.Modules.Tenancy.Application.Platform;
using Solvix.SharedKernel.Web;

[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/tenant")]
public sealed class TenantController(ITenantService tenants) : ApiControllerBase
{
    /// <summary>The tenant resolved from the caller's token.</summary>
    [HttpGet]
    [ProducesResponseType<TenantDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<TenantDto>> GetCurrent(CancellationToken cancellationToken) =>
        Ok(await tenants.GetCurrentAsync(cancellationToken));

    [HttpGet("overview")]
    [ProducesResponseType<TenantOverviewDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<TenantOverviewDto>> Overview(CancellationToken cancellationToken) =>
        Ok(await tenants.GetOverviewAsync(cancellationToken));

    /// <summary>The company's own plan, expiry and limits (read-only; changed by the platform owner).</summary>
    [HttpGet("subscription")]
    [ProducesResponseType<TenantSubscriptionDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<TenantSubscriptionDto>> Subscription(CancellationToken cancellationToken) =>
        Ok(await tenants.GetSubscriptionAsync(cancellationToken));

    [HttpPut]
    [Authorize(Policy = Policies.TenantOwner)]
    [ProducesResponseType<TenantDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<TenantDto>> Update([FromBody] UpdateTenantRequest request, CancellationToken cancellationToken) =>
        Ok(await tenants.UpdateCurrentAsync(request, cancellationToken));
}
