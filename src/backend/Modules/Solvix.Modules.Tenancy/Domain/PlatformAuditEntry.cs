namespace Solvix.Modules.Tenancy.Domain;

using Solvix.SharedKernel.Entities;

/// <summary>
/// Append-only record of what the platform owner did to a company (create, suspend, plan change,
/// password reset). Never contains secrets: a password reset records that it happened, not the value.
/// </summary>
public sealed class PlatformAuditEntry : Entity
{
    public const int ActionMaxLength = 64;
    public const int DetailMaxLength = 2000;

    private PlatformAuditEntry()
    {
    }

    public Guid ActorUserId { get; private set; }

    public string ActorEmail { get; private set; } = string.Empty;

    public string Action { get; private set; } = string.Empty;

    /// <summary>Company affected; deliberately not a foreign key so the trail outlives the company.</summary>
    public Guid? TenantId { get; private set; }

    public string? TenantName { get; private set; }

    public string? TargetEmail { get; private set; }

    public string? Detail { get; private set; }

    public static PlatformAuditEntry Create(
        Guid actorUserId,
        string actorEmail,
        string action,
        Guid? tenantId,
        string? tenantName,
        string? targetEmail = null,
        string? detail = null) =>
        new()
        {
            ActorUserId = actorUserId,
            ActorEmail = actorEmail,
            Action = action,
            TenantId = tenantId,
            TenantName = tenantName,
            TargetEmail = targetEmail,
            Detail = detail is { Length: > DetailMaxLength } ? detail[..DetailMaxLength] : detail,
        };
}

/// <summary>Stable action names written to the audit trail.</summary>
public static class PlatformAuditActions
{
    public const string TenantCreated = "tenant.created";
    public const string TenantSuspended = "tenant.suspended";
    public const string TenantReactivated = "tenant.reactivated";
    public const string SubscriptionChanged = "subscription.changed";
    public const string PasswordReset = "user.password_reset";
}
