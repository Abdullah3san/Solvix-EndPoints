namespace Solvix.Modules.Identity.Application.Provisioning;

using Solvix.Modules.Identity.Domain;
using Solvix.SharedKernel.Identity;

/// <summary>
/// Creates users and memberships on behalf of other modules (tenant
/// registration). Callers are responsible for the surrounding transaction.
/// </summary>
public interface IUserProvisioningService
{
    Task<bool> EmailExistsAsync(string email, CancellationToken cancellationToken);

    Task<User> CreateUserAsync(string email, string displayName, string password, CancellationToken cancellationToken);

    /// <summary>Creates a user whose password was chosen by an operator: it must be replaced at first sign-in.</summary>
    Task<User> CreateUserWithTemporaryPasswordAsync(string email, string displayName, string temporaryPassword, CancellationToken cancellationToken);

    /// <summary>Replaces a user's password with an operator-chosen temporary one.</summary>
    Task<User> ResetToTemporaryPasswordAsync(Guid userId, string temporaryPassword, CancellationToken cancellationToken);

    Task<TenantMembership> AddMembershipAsync(Guid tenantId, Guid userId, TenantRole role, CancellationToken cancellationToken);
}
