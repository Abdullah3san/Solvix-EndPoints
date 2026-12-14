namespace Solvix.Modules.Tenancy.Domain;

using Solvix.SharedKernel.Entities;
using Solvix.SharedKernel.Exceptions;
using Solvix.SharedKernel.Guards;

public enum SubscriptionStatus
{
    /// <summary>Evaluating; access until <see cref="TenantSubscription.ExpiresAtUtc"/> (plus grace).</summary>
    Trial = 1,

    /// <summary>Paid / granted; access until <see cref="TenantSubscription.ExpiresAtUtc"/> (plus grace), or indefinitely without one.</summary>
    Active = 2,

    /// <summary>Ended by the platform owner; no access regardless of dates.</summary>
    Canceled = 3,
}

/// <summary>What a subscription grants right now, derived from status and dates.</summary>
public enum SubscriptionState
{
    Trial = 1,
    Active = 2,

    /// <summary>Past its expiry date but still inside the grace period: access continues.</summary>
    GracePeriod = 3,

    Expired = 4,
    Canceled = 5,
}

/// <summary>
/// The commercial entitlement of a tenant, managed by hand by the platform owner. A platform
/// table (one row per tenant); tenants can read their own through the tenant API but only the
/// platform owner can change it.
/// </summary>
public sealed class TenantSubscription : Entity
{
    public const int NotesMaxLength = 2000;

    private TenantSubscription()
    {
    }

    public Guid TenantId { get; private set; }

    public string PlanCode { get; private set; } = string.Empty;

    public SubscriptionStatus Status { get; private set; }

    public DateTimeOffset StartsAtUtc { get; private set; }

    /// <summary>End of the paid period; null means the subscription does not expire.</summary>
    public DateTimeOffset? ExpiresAtUtc { get; private set; }

    /// <summary>Days of continued access after <see cref="ExpiresAtUtc"/> so a late renewal does not cut a company off.</summary>
    public int GraceDays { get; private set; }

    /// <summary>Enrolled-device limit; null means unlimited.</summary>
    public int? MaxDevices { get; private set; }

    /// <summary>Active-member limit; null means unlimited.</summary>
    public int? MaxUsers { get; private set; }

    public string? Notes { get; private set; }

    public static TenantSubscription Create(
        Guid tenantId,
        string planCode,
        SubscriptionStatus status,
        DateTimeOffset startsAtUtc,
        DateTimeOffset? expiresAtUtc,
        int graceDays,
        int? maxDevices,
        int? maxUsers,
        string? notes)
    {
        var subscription = new TenantSubscription { TenantId = tenantId, StartsAtUtc = startsAtUtc };
        subscription.Apply(planCode, status, expiresAtUtc, graceDays, maxDevices, maxUsers, notes);
        return subscription;
    }

    /// <summary>Replaces the commercial terms. Null limits fall back to the plan's defaults.</summary>
    public void Apply(
        string planCode,
        SubscriptionStatus status,
        DateTimeOffset? expiresAtUtc,
        int graceDays,
        int? maxDevices,
        int? maxUsers,
        string? notes)
    {
        var plan = SubscriptionPlans.Require(planCode);
        if (graceDays is < 0 or > SubscriptionPlans.MaxGraceDays)
        {
            throw new ValidationException("graceDays", $"Grace period must be between 0 and {SubscriptionPlans.MaxGraceDays} days.");
        }

        if (maxDevices is <= 0)
        {
            throw new ValidationException("maxDevices", "Must be greater than zero.");
        }

        if (maxUsers is <= 0)
        {
            throw new ValidationException("maxUsers", "Must be greater than zero.");
        }

        PlanCode = plan.Code;
        Status = status;
        ExpiresAtUtc = expiresAtUtc;
        GraceDays = graceDays;
        MaxDevices = maxDevices ?? plan.MaxDevices;
        MaxUsers = maxUsers ?? plan.MaxUsers;
        Notes = string.IsNullOrWhiteSpace(notes) ? null : Guard.NotNullOrWhiteSpace(notes, "notes", NotesMaxLength);
    }

    /// <summary>Last instant of access; null means no end. A cancelled subscription has none left.</summary>
    public DateTimeOffset? AccessEndsAtUtc =>
        Status == SubscriptionStatus.Canceled
            ? DateTimeOffset.UnixEpoch
            : ExpiresAtUtc?.AddDays(GraceDays);

    public SubscriptionState StateAt(DateTimeOffset now)
    {
        if (Status == SubscriptionStatus.Canceled)
        {
            return SubscriptionState.Canceled;
        }

        if (ExpiresAtUtc is { } expires && now > expires)
        {
            return now <= expires.AddDays(GraceDays) ? SubscriptionState.GracePeriod : SubscriptionState.Expired;
        }

        return Status == SubscriptionStatus.Trial ? SubscriptionState.Trial : SubscriptionState.Active;
    }
}
