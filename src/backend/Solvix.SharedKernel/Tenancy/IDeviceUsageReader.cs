namespace Solvix.SharedKernel.Tenancy;

/// <summary>
/// Cross-tenant device counts for the platform owner's dashboard. Implemented by the
/// Devices module, which owns the data; the caller only ever sees aggregate numbers.
/// </summary>
public interface IDeviceUsageReader
{
    Task<IReadOnlyDictionary<Guid, int>> CountDevicesAsync(IReadOnlyCollection<Guid> tenantIds, CancellationToken cancellationToken);
}
