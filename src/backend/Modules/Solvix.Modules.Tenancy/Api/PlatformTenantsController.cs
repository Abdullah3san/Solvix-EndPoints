namespace Solvix.Modules.Tenancy.Api;

using Asp.Versioning;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Solvix.Modules.Tenancy.Application.Platform;
using Solvix.Modules.Tenancy.Domain;
using Solvix.SharedKernel.Results;
using Solvix.SharedKernel.Web;

/// <summary>
/// The owner dashboard API: onboard companies (invite-only), manage their subscription,
/// suspend them and reset passwords. Platform-owner tokens only.
/// </summary>
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/platform")]
public sealed class PlatformTenantsController(IPlatformTenantService platform) : PlatformControllerBase
{
    [HttpGet("summary")]
    [ProducesResponseType<PlatformSummaryDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PlatformSummaryDto>> Summary(CancellationToken cancellationToken) =>
        Ok(await platform.GetSummaryAsync(cancellationToken));

    [HttpGet("plans")]
    [ProducesResponseType<IReadOnlyList<PlanDto>>(StatusCodes.Status200OK)]
    public ActionResult<IReadOnlyList<PlanDto>> Plans() =>
        Ok(SubscriptionPlans.All
            .Select(p => new PlanDto(p.Code, p.Name, p.MaxDevices, p.MaxUsers, p.Code == SubscriptionPlans.Trial ? SubscriptionPlans.DefaultTrialDays : null))
            .ToList());

    [HttpGet("tenants")]
    [ProducesResponseType<PagedResult<PlatformTenantListItem>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<PlatformTenantListItem>>> List(
        [FromQuery] string? search, [FromQuery] int page = 1, [FromQuery] int pageSize = 25, CancellationToken cancellationToken = default) =>
        Ok(await platform.ListAsync(search, new PageRequest(page, pageSize), cancellationToken));

    [HttpGet("tenants/slug-availability")]
    [ProducesResponseType<SlugAvailabilityResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<SlugAvailabilityResponse>> SlugAvailability([FromQuery] string slug, CancellationToken cancellationToken) =>
        Ok(await platform.CheckSlugAsync(slug ?? string.Empty, cancellationToken));

    [HttpGet("tenants/{tenantId:guid}")]
    [ProducesResponseType<PlatformTenantDetail>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PlatformTenantDetail>> Get(Guid tenantId, CancellationToken cancellationToken) =>
        Ok(await platform.GetAsync(tenantId, cancellationToken));

    /// <summary>Creates a company and its owner; the response carries the owner's one-time temporary password.</summary>
    [HttpPost("tenants")]
    [ProducesResponseType<CreateCompanyResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<CreateCompanyResponse>> Create([FromBody] CreateCompanyRequest request, CancellationToken cancellationToken)
    {
        var result = await platform.CreateAsync(request, cancellationToken);
        return CreatedAtAction(nameof(Get), new { tenantId = result.Company.Id }, result);
    }

    [HttpPut("tenants/{tenantId:guid}/subscription")]
    [ProducesResponseType<PlatformTenantDetail>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PlatformTenantDetail>> UpdateSubscription(Guid tenantId, [FromBody] UpdateSubscriptionRequest request, CancellationToken cancellationToken) =>
        Ok(await platform.UpdateSubscriptionAsync(tenantId, request, cancellationToken));

    [HttpPost("tenants/{tenantId:guid}/suspend")]
    [ProducesResponseType<PlatformTenantDetail>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PlatformTenantDetail>> Suspend(Guid tenantId, CancellationToken cancellationToken) =>
        Ok(await platform.SuspendAsync(tenantId, cancellationToken));

    [HttpPost("tenants/{tenantId:guid}/reactivate")]
    [ProducesResponseType<PlatformTenantDetail>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PlatformTenantDetail>> Reactivate(Guid tenantId, CancellationToken cancellationToken) =>
        Ok(await platform.ReactivateAsync(tenantId, cancellationToken));

    /// <summary>Issues a new one-time temporary password for a member of the company; they must change it at next sign-in.</summary>
    [HttpPost("tenants/{tenantId:guid}/members/{userId:guid}/reset-password")]
    [ProducesResponseType<ResetPasswordResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<ResetPasswordResponse>> ResetPassword(Guid tenantId, Guid userId, CancellationToken cancellationToken) =>
        Ok(await platform.ResetPasswordAsync(tenantId, userId, cancellationToken));

    [HttpGet("audit")]
    [ProducesResponseType<PagedResult<AuditEntryDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<AuditEntryDto>>> Audit(
        [FromQuery] Guid? tenantId, [FromQuery] int page = 1, [FromQuery] int pageSize = 25, CancellationToken cancellationToken = default) =>
        Ok(await platform.ListAuditAsync(tenantId, new PageRequest(page, pageSize), cancellationToken));
}
