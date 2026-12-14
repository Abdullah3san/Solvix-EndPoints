namespace Solvix.Infrastructure.Tenancy;

using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Serilog.Context;
using Solvix.SharedKernel.Exceptions;
using Solvix.SharedKernel.Identity;
using Solvix.SharedKernel.Tenancy;

/// <summary>
/// Resolves the tenant for authenticated requests. The ONLY trusted source is
/// the <c>tid</c> claim of the validated access token. An <c>X-Tenant-Id</c>
/// header is accepted purely as a consistency check: if it is present and
/// disagrees with the token, the request is rejected. The tenant must exist,
/// be active, and the caller must hold an active membership in it.
/// </summary>
public sealed partial class TenantResolutionMiddleware(RequestDelegate next, ILogger<TenantResolutionMiddleware> logger)
{
    public const string TenantHeader = "X-Tenant-Id";

    public async Task InvokeAsync(
        HttpContext context,
        ITenantContextMutator mutator,
        ITenantDirectory directory,
        IMembershipLookup memberships,
        IPlatformAdminLookup platformAdmins)
    {
        ArgumentNullException.ThrowIfNull(context);
        var principal = context.User;
        if (principal.Identity?.IsAuthenticated != true)
        {
            await next(context);
            return;
        }

        // The platform owner has no tenant: the token is accepted only for the platform API (policy
        // PlatformAdmin) and every tenant policy rejects it. The account is re-checked on every
        // request so revoking the flag takes effect immediately.
        if (principal.HasClaim(SolvixClaimTypes.PlatformAdmin, "true"))
        {
            if (!Guid.TryParse(principal.FindFirst(SolvixClaimTypes.Subject)?.Value, out var adminId)
                || !await platformAdmins.IsActiveAsync(adminId, context.RequestAborted))
            {
                throw new ForbiddenException("The platform owner account is not active.");
            }

            await next(context);
            return;
        }

        var tenantClaim = principal.FindFirst(SolvixClaimTypes.TenantId)?.Value;
        var userClaim = principal.FindFirst(SolvixClaimTypes.Subject)?.Value;
        if (!Guid.TryParse(tenantClaim, out var tenantId) || !Guid.TryParse(userClaim, out var userId))
        {
            throw new UnauthorizedException("The access token does not carry a valid tenant.");
        }

        if (context.Request.Headers.TryGetValue(TenantHeader, out var headerValues))
        {
            var header = headerValues.ToString();
            if (!Guid.TryParse(header, out var headerTenant) || headerTenant != tenantId)
            {
                LogTenantHeaderMismatch(logger, header, tenantId);
                throw new CrossTenantAccessException("The X-Tenant-Id header does not match the authenticated tenant.");
            }
        }

        mutator.SetTenant(tenantId, principal.FindFirst(SolvixClaimTypes.TenantSlug)?.Value);

        var tenant = await directory.FindByIdAsync(tenantId, context.RequestAborted)
            ?? throw new ForbiddenException("The tenant no longer exists.");
        if (!tenant.IsActive)
        {
            // Not suspended, so the subscription is what lapsed: say so, the remedy is different.
            throw tenant.Status == TenantStatus.Active
                ? new SubscriptionInactiveException()
                : new TenantInactiveException(tenant.Status.ToString());
        }

        var membership = await memberships.FindAsync(tenantId, userId, context.RequestAborted);
        if (membership is not { IsActive: true })
        {
            throw new ForbiddenException("Your membership in this workspace is no longer active.");
        }

        // A temporary (operator-issued) password must be replaced before anything else is allowed.
        if (principal.HasClaim(SolvixClaimTypes.PasswordChangeRequired, "true") && !IsAllowedWhilePasswordChangeIsPending(context.Request.Path))
        {
            throw new PasswordChangeRequiredException();
        }

        using (LogContext.PushProperty("TenantId", tenantId))
        using (LogContext.PushProperty("TenantSlug", tenant.Slug))
        using (LogContext.PushProperty("UserId", userId))
        {
            await next(context);
        }
    }

    private static bool IsAllowedWhilePasswordChangeIsPending(PathString path) =>
        path.Value is { } value
        && (value.EndsWith("/auth/change-password", StringComparison.OrdinalIgnoreCase)
            || value.EndsWith("/auth/me", StringComparison.OrdinalIgnoreCase));

    [LoggerMessage(Level = LogLevel.Warning, Message = "Rejected request: X-Tenant-Id header '{Header}' does not match token tenant {TenantId}")]
    private static partial void LogTenantHeaderMismatch(ILogger logger, string header, Guid tenantId);
}
