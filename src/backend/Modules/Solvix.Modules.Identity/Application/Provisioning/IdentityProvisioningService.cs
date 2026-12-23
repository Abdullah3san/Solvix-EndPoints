namespace Solvix.Modules.Identity.Application.Provisioning;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Solvix.Modules.Identity.Application.Access;
using Solvix.Modules.Identity.Application.Audit;
using Solvix.Modules.Identity.Application.Emails;
using Solvix.Modules.Identity.Application.Security;
using Solvix.Modules.Identity.Application.Sessions;
using Solvix.Modules.Identity.Configuration;
using Solvix.Modules.Identity.Domain;
using Solvix.SharedKernel.Abstractions;
using Solvix.SharedKernel.Exceptions;
using Solvix.SharedKernel.Persistence;
using Solvix.SharedKernel.Tenancy;

internal sealed class IdentityProvisioningService(
    ISolvixDbContext db,
    IPasswordService passwords,
    ILoginAttemptTracker attempts,
    ISessionManager sessions,
    IAccessCache accessCache,
    IAuthAuditLog audit,
    IAuthEmails emails,
    IClock clock,
    IOptions<IdentitySecurityOptions> options) : IIdentityProvisioningService
{
    public Task<bool> EmailExistsAsync(string email, CancellationToken cancellationToken)
    {
        var normalized = User.NormalizeEmail(email);
        return db.Set<User>().AnyAsync(u => u.NormalizedEmail == normalized, cancellationToken);
    }

    public async Task<TemporaryCredential> CreateTenantOwnerAsync(TenantDescriptor tenant, string email, string displayName, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(tenant);

        // Every tenant owns its own copy of the built-in roles and its own policy row.
        var baseline = options.Value.Baseline();
        var roles = SystemRoles.All.Select(definition => Role.CreateSystem(tenant.Id, definition)).ToList();
        db.Set<Role>().AddRange(roles);
        db.Set<TenantSecurityPolicy>().Add(TenantSecurityPolicy.CreateDefault(tenant.Id, baseline));

        var now = clock.UtcNow;
        var user = User.Create(email, displayName, "pending", now);
        var password = TemporaryPassword.Generate(PasswordRules.From(baseline), user.Email, user.DisplayName);
        user.SetTemporaryPassword(passwords.Hash(user, password), now);

        // The platform owner vouches for the address; the person never signed up for a confirmation e-mail.
        user.MarkEmailVerified(now);
        db.Set<User>().Add(user);

        var membership = TenantMembership.Create(tenant.Id, user.Id);
        membership.SetRoles([roles.Single(r => r.SystemKey == SystemRoles.SuperAdministratorKey).Id]);
        db.Set<TenantMembership>().Add(membership);

        audit.Record(AuditEvents.TenantRegistered, AuditOutcome.Success, tenant.Id, user.Id, user.Email);
        await db.SaveChangesAsync(cancellationToken);
        return new TemporaryCredential(user.Id, user.Email, user.DisplayName, password, CompanyCount: 1);
    }

    public async Task<TemporaryCredential> ResetPasswordAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await db.Set<User>().FirstOrDefaultAsync(u => u.Id == userId, cancellationToken)
            ?? throw new NotFoundException("User", userId);
        if (user.IsPlatformAdmin)
        {
            throw new ForbiddenException("The owner's own password is changed in the owner console, not reset.", "platform_account");
        }

        var rules = await passwords.GetRulesAsync(user.Id, additionalTenantId: null, cancellationToken);
        var password = TemporaryPassword.Generate(rules, user.Email, user.DisplayName);

        // Kept in the history so the person cannot simply go back to the password that was just replaced.
        db.Set<PasswordHistoryEntry>().Add(PasswordHistoryEntry.Record(user.Id, user.PasswordHash));
        user.SetTemporaryPassword(passwords.Hash(user, password), clock.UtcNow);

        await attempts.ClearAsync(user.Id, cancellationToken);
        await sessions.RevokeAllAsync(user.Id, tenantId: null, exceptSessionId: null, SessionRevocationReasons.PasswordResetByOperator, cancellationToken);
        await accessCache.InvalidateUserEverywhereAsync(user.Id, cancellationToken);

        var companies = await db.Set<TenantMembership>().IgnoreQueryFilters().CountAsync(m => m.UserId == user.Id && m.IsActive, cancellationToken);
        return new TemporaryCredential(user.Id, user.Email, user.DisplayName, password, companies);
    }

    public void NotifyPasswordReset(TemporaryCredential credential)
    {
        ArgumentNullException.ThrowIfNull(credential);
        emails.SendPasswordReplaced(credential.Email, credential.DisplayName);
    }
}
