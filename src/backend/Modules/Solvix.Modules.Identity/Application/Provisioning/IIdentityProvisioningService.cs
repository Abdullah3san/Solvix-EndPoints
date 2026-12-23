namespace Solvix.Modules.Identity.Application.Provisioning;

using Solvix.SharedKernel.Tenancy;

/// <summary>
/// A password chosen by the system for someone else to sign in with once. It is
/// returned to the platform owner exactly once and never stored, logged or e-mailed.
/// </summary>
/// <param name="CompanyCount">How many companies the person belongs to: the password opens all of them.</param>
public sealed record TemporaryCredential(Guid UserId, string Email, string DisplayName, string TemporaryPassword, int CompanyCount);

/// <summary>
/// What the platform owner can do to the accounts of a company, on behalf of the
/// Tenancy module. Callers run in platform scope and own the surrounding transaction.
/// </summary>
public interface IIdentityProvisioningService
{
    Task<bool> EmailExistsAsync(string email, CancellationToken cancellationToken);

    /// <summary>Creates a company's roles and security policy and its first user, as Super Administrator.</summary>
    Task<TemporaryCredential> CreateTenantOwnerAsync(TenantDescriptor tenant, string email, string displayName, CancellationToken cancellationToken);

    /// <summary>
    /// Replaces a person's password with a temporary one, ends all their sessions and lifts a
    /// lockout. Their second factor stays on. Adds to the unit of work; the caller saves and
    /// then calls <see cref="NotifyPasswordReset"/>.
    /// </summary>
    Task<TemporaryCredential> ResetPasswordAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Tells the person by e-mail that their password was replaced (without the password). Call after the commit.</summary>
    void NotifyPasswordReset(TemporaryCredential credential);
}
