namespace Solvix.Modules.Identity.Application.Platform;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Solvix.Modules.Identity.Application.Account;
using Solvix.Modules.Identity.Application.Access;
using Solvix.Modules.Identity.Application.Audit;
using Solvix.Modules.Identity.Application.Auth;
using Solvix.Modules.Identity.Application.Emails;
using Solvix.Modules.Identity.Application.Mfa;
using Solvix.Modules.Identity.Application.Security;
using Solvix.Modules.Identity.Application.Sessions;
using Solvix.Modules.Identity.Configuration;
using Solvix.Modules.Identity.Domain;
using Solvix.SharedKernel.Exceptions;
using Solvix.SharedKernel.Identity;
using Solvix.SharedKernel.Persistence;
using Solvix.SharedKernel.Platform;
using Solvix.SharedKernel.Tenancy;

public interface IPlatformAuthService
{
    Task<PlatformLoginResponse> LoginAsync(PlatformLoginRequest request, CancellationToken cancellationToken);

    Task<UserDto> GetCurrentAsync(CancellationToken cancellationToken);

    /// <summary>Changes the owner's password. Every token issued before stops working; the returned one replaces the caller's.</summary>
    Task<PlatformSessionDto> ChangePasswordAsync(ChangePasswordRequest request, CancellationToken cancellationToken);
}

/// <summary>
/// The owner console's own sign-in, with the same protections as the company
/// sign-in (reserved attempts and lockout, constant-time failures, second factor).
/// It issues a token without a tenant, which no company endpoint accepts. An
/// account that is not the platform owner gets the same answer as an unknown one.
/// </summary>
internal sealed partial class PlatformAuthService(
    ISolvixDbContext db,
    IPasswordService passwords,
    ILoginAttemptTracker attempts,
    ISecondFactorVerifier secondFactor,
    ISessionManager sessions,
    IAccessCache accessCache,
    ITokenService tokens,
    IAuthAuditLog audit,
    IAuthEmails emails,
    ITenantContextMutator tenantContextMutator,
    ICurrentUser currentUser,
    IOptions<PlatformOptions> options,
    ILogger<PlatformAuthService> logger) : IPlatformAuthService
{
    public async Task<PlatformLoginResponse> LoginAsync(PlatformLoginRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var platformScope = tenantContextMutator.BeginPlatformScope();

        var normalized = User.NormalizeEmail(request.Email);
        var user = await db.Set<User>().FirstOrDefaultAsync(u => u.NormalizedEmail == normalized, cancellationToken);
        if (user is not { IsPlatformAdmin: true, IsActive: true })
        {
            // The password of a company account is never checked here, so this door cannot be used to guess it.
            passwords.VerifyDummy(request.Password);
            throw await RejectAsync(null, request.Email, "not_the_owner", cancellationToken);
        }

        // Reserve one of the remaining attempts BEFORE looking at the password.
        if (!await attempts.TryBeginAsync(user.Id, cancellationToken))
        {
            passwords.VerifyDummy(request.Password);
            throw await RejectAsync(user, user.Email, "locked_out", cancellationToken);
        }

        if (!passwords.Verify(user, request.Password))
        {
            await LockIfExhaustedAsync(user, cancellationToken);
            throw await RejectAsync(user, user.Email, "wrong_password", cancellationToken);
        }

        if (user.MfaEnabled)
        {
            if (string.IsNullOrWhiteSpace(request.Code) && string.IsNullOrWhiteSpace(request.RecoveryCode))
            {
                await attempts.ReleaseAsync(user.Id, cancellationToken);
                await db.SaveChangesAsync(cancellationToken);
                return new PlatformLoginResponse(true, null);
            }

            if (!await secondFactor.VerifyAsync(user, request.Code, request.RecoveryCode, cancellationToken))
            {
                await LockIfExhaustedAsync(user, cancellationToken);
                await RejectAsync(user, user.Email, "wrong_code", cancellationToken);
                throw new UnauthorizedException("The code is not valid. Try again with a new code.", "mfa_code_invalid");
            }
        }

        await attempts.RecordSuccessAsync(user.Id, cancellationToken);
        audit.Record(PlatformAuditActions.LoginSucceeded, AuditOutcome.Success, tenantId: null, user.Id, user.Email, detail: user.MfaEnabled ? "mfa" : "password");
        await db.SaveChangesAsync(cancellationToken);
        return new PlatformLoginResponse(false, Issue(user));
    }

    public async Task<UserDto> GetCurrentAsync(CancellationToken cancellationToken)
    {
        var userId = currentUser.RequireUserId();
        var user = await db.Set<User>().AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, cancellationToken)
            ?? throw new UnauthorizedException();
        return ToDto(user);
    }

    public async Task<PlatformSessionDto> ChangePasswordAsync(ChangePasswordRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var userId = currentUser.RequireUserId();
        using var platformScope = tenantContextMutator.BeginPlatformScope();
        var user = await db.Set<User>().FirstOrDefaultAsync(u => u.Id == userId, cancellationToken)
            ?? throw new UnauthorizedException();

        // A credential check like any other: it counts towards lockout.
        if (!await attempts.TryBeginAsync(user.Id, cancellationToken))
        {
            throw WrongCurrentPassword();
        }

        if (!passwords.Verify(user, request.CurrentPassword))
        {
            await LockIfExhaustedAsync(user, cancellationToken);
            audit.Record(PlatformAuditActions.PasswordChanged, AuditOutcome.Failure, tenantId: null, user.Id, user.Email, detail: "wrong_current_password");
            await db.SaveChangesAsync(cancellationToken);
            throw WrongCurrentPassword();
        }

        await attempts.ReleaseAsync(user.Id, cancellationToken);
        await passwords.ChangeAsync(user, request.NewPassword, "newPassword", additionalTenantId: null, cancellationToken);
        await accessCache.InvalidateUserEverywhereAsync(user.Id, cancellationToken);

        // The owner may also be a member of a company; those sessions rest on the old password too.
        await sessions.RevokeAllAsync(user.Id, tenantId: null, exceptSessionId: null, SessionRevocationReasons.PasswordChanged, cancellationToken);
        audit.Record(PlatformAuditActions.PasswordChanged, AuditOutcome.Success, tenantId: null, user.Id, user.Email);
        await db.SaveChangesAsync(cancellationToken);
        emails.SendPasswordChanged(user.Email, user.DisplayName);
        return Issue(user);
    }

    private static ValidationException WrongCurrentPassword() => new("currentPassword", "The current password is not correct.");

    private static UserDto ToDto(User user) => new(user.Id, user.Email, user.DisplayName);

    private PlatformSessionDto Issue(User user)
    {
        var token = tokens.IssuePlatform(user, TimeSpan.FromMinutes(options.Value.SessionMinutes));
        return new PlatformSessionDto(token.AccessToken, token.ExpiresAtUtc, ToDto(user));
    }

    private async Task LockIfExhaustedAsync(User user, CancellationToken cancellationToken)
    {
        if (await attempts.RecordFailureAsync(user.Id, cancellationToken) is { } until)
        {
            audit.Record(AuditEvents.AccountLocked, AuditOutcome.Failure, tenantId: null, user.Id, user.Email, detail: $"until={until:O}");
            emails.SendAccountLocked(user.Email, user.DisplayName, until);
        }
    }

    /// <summary>Records the failure and returns the one answer every failed sign-in gets.</summary>
    private async Task<UnauthorizedException> RejectAsync(User? user, string email, string reason, CancellationToken cancellationToken)
    {
        audit.Record(PlatformAuditActions.LoginFailed, AuditOutcome.Failure, tenantId: null, user?.Id, email, detail: reason);
        await db.SaveChangesAsync(cancellationToken);
        LogRejected(logger, reason);
        return new UnauthorizedException("Invalid e-mail or password.", "invalid_credentials");
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Owner console sign-in rejected: {Reason}")]
    private static partial void LogRejected(ILogger logger, string reason);
}
