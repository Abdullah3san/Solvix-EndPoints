namespace Solvix.Modules.Devices.Application;

using Microsoft.EntityFrameworkCore;
using Solvix.Modules.Devices.Domain;
using Solvix.SharedKernel.Persistence;
using Solvix.SharedKernel.Tenancy;

/// <summary>
/// Aggregate-only, cross-tenant device counts for the platform owner. Runs in platform scope
/// (the single audited RLS escape hatch) and never returns anything but counts.
/// </summary>
internal sealed class DeviceUsageReader(ISolvixDbContext db, ITenantContextMutator tenantContextMutator) : IDeviceUsageReader
{
    public async Task<IReadOnlyDictionary<Guid, int>> CountDevicesAsync(IReadOnlyCollection<Guid> tenantIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(tenantIds);
        if (tenantIds.Count == 0)
        {
            return new Dictionary<Guid, int>();
        }

        using var platformScope = tenantContextMutator.BeginPlatformScope();
        var rows = await db.Set<Device>()
            .IgnoreQueryFilters()
            .Where(d => tenantIds.Contains(d.TenantId) && d.RetiredAtUtc == null)
            .GroupBy(d => d.TenantId)
            .Select(g => new { TenantId = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);
        return rows.ToDictionary(r => r.TenantId, r => r.Count);
    }
}
