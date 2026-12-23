namespace Solvix.Modules.Tenancy.Api;

using Asp.Versioning;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Solvix.Modules.Billing.Application;
using Solvix.Modules.Tenancy.Application.Platform;
using Solvix.SharedKernel.Authorization;
using Solvix.SharedKernel.Results;
using Solvix.SharedKernel.Web;

/// <summary>
/// The owner console: create companies, manage their subscription, suspend them and
/// reset passwords. Only the platform owner's token opens it.
/// </summary>
[ApiVersion(1.0)]
[PlatformAdmin]
[Route("api/v{version:apiVersion}/platform")]
public sealed class PlatformTenantsController(IPlatformTenantService companies, IPlatformBillingService billing) : PlatformControllerBase
{
    [HttpGet("summary")]
    [ProducesResponseType<PlatformSummaryDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PlatformSummaryDto>> Summary(CancellationToken cancellationToken) =>
        Ok(await companies.GetSummaryAsync(cancellationToken));

    /// <summary>Every plan that can be assigned, including the custom ones customers cannot choose themselves.</summary>
    [HttpGet("plans")]
    [ProducesResponseType<IReadOnlyList<PlanDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<PlanDto>>> Plans(CancellationToken cancellationToken) =>
        Ok(await companies.ListPlansAsync(cancellationToken));

    [HttpGet("tenants")]
    [ProducesResponseType<PagedResult<PlatformCompanyListItem>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<PlatformCompanyListItem>>> List(
        [FromQuery] string? search, [FromQuery] int page = 1, [FromQuery] int pageSize = 25, CancellationToken cancellationToken = default) =>
        Ok(await companies.ListAsync(search, new PageRequest(page, pageSize), cancellationToken));

    [HttpGet("tenants/slug-availability")]
    [ProducesResponseType<SlugAvailabilityResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<SlugAvailabilityResponse>> SlugAvailability([FromQuery] string? slug, CancellationToken cancellationToken) =>
        Ok(await companies.CheckSlugAsync(slug ?? string.Empty, cancellationToken));

    [HttpGet("tenants/{tenantId:guid}")]
    [ProducesResponseType<PlatformCompanyDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PlatformCompanyDto>> Get(Guid tenantId, CancellationToken cancellationToken) =>
        Ok(await companies.GetAsync(tenantId, cancellationToken));

    /// <summary>Creates a company and its first administrator. The response carries that person's temporary password, once.</summary>
    [HttpPost("tenants")]
    [ProducesResponseType<CreateCompanyResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<CreateCompanyResponse>> Create([FromBody] CreateCompanyRequest request, CancellationToken cancellationToken) =>
        SecretResult(StatusCodes.Status201Created, await companies.CreateAsync(request, cancellationToken));

    /// <summary>Replaces the terms from now on. Also brings back a subscription that ended.</summary>
    [HttpPut("tenants/{tenantId:guid}/subscription")]
    [ProducesResponseType<PlatformCompanyDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PlatformCompanyDto>> SetSubscription(Guid tenantId, [FromBody] SubscriptionTerms request, CancellationToken cancellationToken)
    {
        await billing.SetTermsAsync(tenantId, request, cancellationToken);
        return Ok(await companies.GetAsync(tenantId, cancellationToken));
    }

    /// <summary>Ends the subscription at once: the company keeps its data but can only open its billing page.</summary>
    [HttpPost("tenants/{tenantId:guid}/subscription/end")]
    [ProducesResponseType<PlatformCompanyDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PlatformCompanyDto>> EndSubscription(Guid tenantId, CancellationToken cancellationToken)
    {
        await billing.EndSubscriptionAsync(tenantId, cancellationToken);
        return Ok(await companies.GetAsync(tenantId, cancellationToken));
    }

    /// <summary>Shuts the whole company out, devices included, until it is reactivated.</summary>
    [HttpPost("tenants/{tenantId:guid}/suspend")]
    [ProducesResponseType<PlatformCompanyDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PlatformCompanyDto>> Suspend(Guid tenantId, CancellationToken cancellationToken) =>
        Ok(await companies.SuspendAsync(tenantId, cancellationToken));

    [HttpPost("tenants/{tenantId:guid}/reactivate")]
    [ProducesResponseType<PlatformCompanyDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PlatformCompanyDto>> Reactivate(Guid tenantId, CancellationToken cancellationToken) =>
        Ok(await companies.ReactivateAsync(tenantId, cancellationToken));

    /// <summary>The company's latest invoices.</summary>
    [HttpGet("tenants/{tenantId:guid}/invoices")]
    [ProducesResponseType<IReadOnlyList<InvoiceDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<InvoiceDto>>> Invoices(Guid tenantId, CancellationToken cancellationToken) =>
        Ok(await companies.ListInvoicesAsync(tenantId, cancellationToken));

    /// <summary>Records a payment received outside the product (bank transfer, cash) and applies what the invoice was for.</summary>
    [HttpPost("tenants/{tenantId:guid}/invoices/{invoiceId:guid}/mark-paid")]
    [ProducesResponseType<InvoiceDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<InvoiceDto>> MarkInvoicePaid(
        Guid tenantId, Guid invoiceId, [FromBody] OperatorMarkPaidRequest request, CancellationToken cancellationToken) =>
        Ok(await billing.MarkInvoicePaidAsync(tenantId, invoiceId, request, cancellationToken));

    /// <summary>Replaces a member's password with a temporary one, returned once, and signs them out everywhere.</summary>
    [HttpPost("tenants/{tenantId:guid}/members/{userId:guid}/reset-password")]
    [ProducesResponseType<ResetPasswordResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<ResetPasswordResponse>> ResetPassword(Guid tenantId, Guid userId, CancellationToken cancellationToken) =>
        SecretResult(StatusCodes.Status200OK, await companies.ResetPasswordAsync(tenantId, userId, cancellationToken));

    [HttpGet("audit")]
    [ProducesResponseType<PagedResult<PlatformAuditEntryDto>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PagedResult<PlatformAuditEntryDto>>> Audit(
        [FromQuery] Guid? tenantId, [FromQuery] int page = 1, [FromQuery] int pageSize = 25, CancellationToken cancellationToken = default) =>
        Ok(await companies.ListAuditAsync(tenantId, new PageRequest(page, pageSize), cancellationToken));

    /// <summary>A response with a password in it must not be kept by a browser or a proxy.</summary>
    private ObjectResult SecretResult(int statusCode, object value)
    {
        Response.Headers.CacheControl = "no-store";
        return StatusCode(statusCode, value);
    }
}
