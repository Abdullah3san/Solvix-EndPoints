namespace Solvix.SharedKernel.Tenancy;

/// <summary>
/// Read-only, platform-level lookup of tenants used by cross-cutting
/// components (tenant resolution, authentication) that run before a tenant
/// scope exists. Implemented by the Tenancy module.
/// </summary>
public interface ITenantDirectory
{
    Task<TenantDescriptor?> FindByIdAsync(Guid tenantId, CancellationToken cancellationToken);

    Task<TenantDescriptor?> FindBySlugAsync(string slug, CancellationToken cancellationToken);
}

/// <summary>
/// What every request needs to know about a tenant. Besides the lifecycle
/// <see cref="Status"/> it carries the subscription entitlement, so a lapsed
/// subscription switches a tenant off through the same <see cref="IsActive"/>
/// check that already guards user and device traffic.
/// </summary>
/// <param name="AccessEndsAtUtc">
/// Last instant the subscription grants access (expiry plus grace period); null means no expiry.
/// A cancelled subscription is stored as an instant in the past.
/// </param>
/// <param name="MaxDevices">Plan limit on enrolled devices; null means unlimited.</param>
/// <param name="MaxUsers">Plan limit on active members; null means unlimited.</param>
/// <param name="PlanCode">Plan the tenant is on, for display.</param>
public sealed record TenantDescriptor(
    Guid Id,
    string Slug,
    string Name,
    TenantStatus Status,
    DateTimeOffset? AccessEndsAtUtc = null,
    int? MaxDevices = null,
    int? MaxUsers = null,
    string? PlanCode = null)
{
    /// <summary>True while the subscription still grants access.</summary>
    public bool IsSubscriptionActive => AccessEndsAtUtc is null || AccessEndsAtUtc > DateTimeOffset.UtcNow;

    /// <summary>The tenant may be used: not suspended and the subscription has not lapsed.</summary>
    public bool IsActive => Status == TenantStatus.Active && IsSubscriptionActive;

    /// <summary>Human-readable reason shown when <see cref="IsActive"/> is false.</summary>
    public string InactiveReason => Status != TenantStatus.Active ? Status.ToString() : "SubscriptionExpired";
}

public enum TenantStatus
{
    Active = 1,
    Suspended = 2,
    PendingDeletion = 3,
}
