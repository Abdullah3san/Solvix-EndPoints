namespace Solvix.Modules.Identity.Application.Platform;

using Microsoft.EntityFrameworkCore;
using Solvix.Modules.Identity.Domain;
using Solvix.SharedKernel.Persistence;
using Solvix.SharedKernel.Platform;

/// <summary>Reads the account on every owner request (not cached: there is one owner and the console is rarely used).</summary>
internal sealed class PlatformAdminLookup(ISolvixDbContext db) : IPlatformAdminLookup
{
    public async Task<bool> IsCurrentAsync(Guid userId, string credentialStamp, CancellationToken cancellationToken)
    {
        var account = await db.Set<User>()
            .AsNoTracking()
            .Where(u => u.Id == userId && u.IsActive && u.IsPlatformAdmin)
            .Select(u => new { u.PasswordChangedAtUtc, u.MfaEnabledAtUtc })
            .FirstOrDefaultAsync(cancellationToken);
        return account is not null
            && string.Equals(PlatformCredentialStamp.For(account.PasswordChangedAtUtc, account.MfaEnabledAtUtc), credentialStamp, StringComparison.Ordinal);
    }
}
