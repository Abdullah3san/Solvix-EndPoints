namespace Solvix.Modules.Identity.Application.Platform;

using Microsoft.EntityFrameworkCore;
using Solvix.Modules.Identity.Domain;
using Solvix.SharedKernel.Identity;
using Solvix.SharedKernel.Persistence;
using Solvix.SharedKernel.Tenancy;

/// <summary>Checks, per request, that the holder of a platform token is still an active platform owner.</summary>
internal sealed class PlatformAdminLookup(ISolvixDbContext db, ITenantContextMutator tenantContextMutator) : IPlatformAdminLookup
{
    public async Task<bool> IsActiveAsync(Guid userId, CancellationToken cancellationToken)
    {
        using var platformScope = tenantContextMutator.BeginPlatformScope();
        return await db.Set<User>().AsNoTracking()
            .AnyAsync(u => u.Id == userId && u.IsActive && u.IsPlatformAdmin, cancellationToken);
    }
}
