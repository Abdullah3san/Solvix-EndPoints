namespace Solvix.Modules.Devices.Application.Devices;

using Microsoft.EntityFrameworkCore;
using Solvix.Modules.Devices.Domain;
using Solvix.SharedKernel.Billing;
using Solvix.SharedKernel.Persistence;

/// <summary>Billable devices are the active (non-retired) devices; retiring a device frees its slot.</summary>
internal sealed class DeviceUsageReader(ISolvixDbContext db) : IDeviceUsageReader
{
    public Task<int> CountBillableDevicesAsync(CancellationToken cancellationToken) =>
        db.Set<Device>().CountAsync(d => d.Status == DeviceStatus.Active, cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, int>> CountBillableDevicesByTenantAsync(IReadOnlyCollection<Guid> tenantIds, CancellationToken cancellationToken) =>
        await db.Set<Device>()
            .IgnoreQueryFilters()
            .Where(d => d.Status == DeviceStatus.Active && tenantIds.Contains(d.TenantId))
            .GroupBy(d => d.TenantId)
            .Select(g => new { TenantId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.TenantId, x => x.Count, cancellationToken);
}
