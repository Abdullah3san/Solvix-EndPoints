namespace Solvix.Modules.Billing.Application;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Solvix.Modules.Billing.Configuration;
using Solvix.Modules.Billing.Domain;
using Solvix.SharedKernel.Abstractions;
using Solvix.SharedKernel.Billing;
using Solvix.SharedKernel.Persistence;
using Solvix.SharedKernel.Tenancy;

/// <summary>
/// The server-side source of truth for plan limits. Other modules call this on every operation that adds
/// billable resources; nothing here can be bypassed from the client.
/// </summary>
internal sealed class EntitlementService(ISolvixDbContext db, IOptions<BillingOptions> options, IClock clock) : IDeviceEntitlementProvider
{
    public async Task<DeviceEntitlement> GetAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        // Explicit tenant filter in addition to the global filter and RLS: the id is a parameter, not ambient state.
        var subscription = await db.Set<Subscription>().AsNoTracking().FirstOrDefaultAsync(s => s.TenantId == tenantId, cancellationToken);
        return EntitlementEvaluator.Evaluate(subscription, clock.UtcNow, TimeSpan.FromDays(options.Value.GracePeriodDays));
    }
}
