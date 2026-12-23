namespace Solvix.Modules.Identity.Application.Mfa;

using Microsoft.EntityFrameworkCore;
using Solvix.Modules.Identity.Application.Security;
using Solvix.Modules.Identity.Domain;
using Solvix.SharedKernel.Abstractions;
using Solvix.SharedKernel.Persistence;

/// <summary>
/// Checks the second factor of a sign-in. The caller reserves the attempt
/// (<see cref="ILoginAttemptTracker"/>) before and records the outcome after.
/// </summary>
public interface ISecondFactorVerifier
{
    /// <summary>Accepts an authenticator code or, when only that is given, a recovery code. Each works once.</summary>
    Task<bool> VerifyAsync(User user, string? code, string? recoveryCode, CancellationToken cancellationToken);
}

internal sealed class SecondFactorVerifier(ISolvixDbContext db, ISecretProtector protector, IClock clock) : ISecondFactorVerifier
{
    public async Task<bool> VerifyAsync(User user, string? code, string? recoveryCode, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(user);
        if (!string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(recoveryCode))
        {
            var step = Totp.Verify(protector.Unprotect(user.MfaSecret!), code, clock.UtcNow, user.MfaLastUsedStep);
            if (step is not { } matched)
            {
                return false;
            }

            // Atomic claim of the time step: the same code can never be accepted twice, even by parallel requests.
            var claimed = await db.Set<User>()
                .Where(u => u.Id == user.Id && (u.MfaLastUsedStep == null || u.MfaLastUsedStep < matched))
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.MfaLastUsedStep, (long?)matched), cancellationToken);
            return claimed == 1;
        }

        if (RecoveryCodes.Normalize(recoveryCode) is not { } recovery)
        {
            return false;
        }

        var hash = protector.KeyedHash(recovery);
        var now = clock.UtcNow;

        // Atomic single use: only one request can flip used_at_utc from NULL.
        var used = await db.Set<UserRecoveryCode>()
            .Where(c => c.UserId == user.Id && c.CodeHash == hash && c.UsedAtUtc == null)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.UsedAtUtc, (DateTimeOffset?)now), cancellationToken);
        return used == 1;
    }
}
