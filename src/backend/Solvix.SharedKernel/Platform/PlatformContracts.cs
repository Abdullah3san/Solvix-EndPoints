namespace Solvix.SharedKernel.Platform;

/// <summary>
/// Confirms on every request that an owner token still belongs to an active
/// platform owner and was issued for the current credentials. Implemented by the Identity module.
/// </summary>
public interface IPlatformAdminLookup
{
    /// <param name="credentialStamp">Value of the token's platform claim; changes when the password or the second factor changes.</param>
    Task<bool> IsCurrentAsync(Guid userId, string credentialStamp, CancellationToken cancellationToken);
}

/// <summary>
/// Records what the platform owner does to a company in the append-only audit
/// trail, in the caller's unit of work: the entry is committed together with the
/// change it describes. Never pass secrets in <c>detail</c>; the company's own
/// administrators can read these entries.
/// </summary>
public interface IPlatformAuditLog
{
    void Record(string action, Guid tenantId, Guid? targetUserId = null, string? targetEmail = null, string? detail = null);
}

/// <summary>Names of the owner's audit events. Stable: they are part of the API and of exported logs.</summary>
public static class PlatformAuditActions
{
    public const string Prefix = "platform.";

    public const string LoginSucceeded = Prefix + "login_succeeded";
    public const string LoginFailed = Prefix + "login_failed";
    public const string PasswordChanged = Prefix + "password_changed";
    public const string CompanyCreated = Prefix + "company_created";
    public const string CompanySuspended = Prefix + "company_suspended";
    public const string CompanyReactivated = Prefix + "company_reactivated";
    public const string SubscriptionChanged = Prefix + "subscription_changed";
    public const string SubscriptionEnded = Prefix + "subscription_ended";
    public const string SubscriptionSuspended = Prefix + "subscription_suspended";
    public const string SubscriptionReactivated = Prefix + "subscription_reactivated";
    public const string TaxRateChanged = Prefix + "tax_rate_changed";
    public const string InvoicePaid = Prefix + "invoice_paid";
    public const string MemberPasswordReset = Prefix + "member_password_reset";
}
