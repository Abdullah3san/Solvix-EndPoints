namespace Solvix.Modules.Billing.Application;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Solvix.Modules.Billing.Configuration;
using Solvix.Modules.Billing.Domain;
using Solvix.SharedKernel.Abstractions;
using Solvix.SharedKernel.Persistence;

/// <summary>What the owner console shows about subscriptions, across companies. Every method requires platform scope.</summary>
public interface IPlatformSubscriptionReader
{
    /// <summary>Every plan that can be assigned, including the custom ones customers cannot pick themselves.</summary>
    Task<IReadOnlyList<PlanDto>> ListPlansAsync(CancellationToken cancellationToken);

    /// <summary>Subscriptions by company; companies without one are absent. Null means all companies.</summary>
    Task<IReadOnlyDictionary<Guid, SubscriptionDto>> FindAsync(IReadOnlyCollection<Guid>? tenantIds, CancellationToken cancellationToken);

    /// <summary>A company's most recent invoices, newest first.</summary>
    Task<IReadOnlyList<InvoiceDto>> ListRecentInvoicesAsync(Guid tenantId, int count, CancellationToken cancellationToken);
}

internal sealed class PlatformSubscriptionReader(ISolvixDbContext db, IOptions<BillingOptions> options, IClock clock) : IPlatformSubscriptionReader
{
    public async Task<IReadOnlyList<PlanDto>> ListPlansAsync(CancellationToken cancellationToken) =>
        await db.Set<Plan>().AsNoTracking()
            .Where(p => p.IsActive)
            .OrderBy(p => p.SortOrder)
            .Select(p => new PlanDto(p.Id, p.Code, p.Name, p.Description, p.DeviceLimit, p.MonthlyPriceMinor, p.AnnualPriceMinor, p.Currency, p.DeviceLimit == null))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, SubscriptionDto>> FindAsync(IReadOnlyCollection<Guid>? tenantIds, CancellationToken cancellationToken)
    {
        var query = db.Set<Subscription>().IgnoreQueryFilters().AsNoTracking();
        if (tenantIds is not null)
        {
            query = query.Where(s => tenantIds.Contains(s.TenantId));
        }

        var subscriptions = await query.ToListAsync(cancellationToken);
        var names = await db.Set<Plan>().AsNoTracking().ToDictionaryAsync(p => p.Id, p => p.Name, cancellationToken);
        var now = clock.UtcNow;
        var grace = TimeSpan.FromDays(options.Value.GracePeriodDays);
        return subscriptions.ToDictionary(s => s.TenantId, s => BillingMapper.ToDto(s, names.GetValueOrDefault(s.PlanId, s.PlanCode), now, grace));
    }

    public async Task<IReadOnlyList<InvoiceDto>> ListRecentInvoicesAsync(Guid tenantId, int count, CancellationToken cancellationToken)
    {
        var invoices = await db.Set<Invoice>().IgnoreQueryFilters().AsNoTracking()
            .Where(i => i.TenantId == tenantId)
            .OrderByDescending(i => i.IssuedAtUtc).ThenByDescending(i => i.Number)
            .Take(count)
            .ToListAsync(cancellationToken);
        return [.. invoices.Select(BillingMapper.ToDto)];
    }
}
