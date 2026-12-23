namespace Solvix.Modules.Billing.Application;

using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Options;
using Solvix.Modules.Billing.Configuration;
using Solvix.Modules.Billing.Domain;
using Solvix.SharedKernel.Abstractions;
using Solvix.SharedKernel.Billing;
using Solvix.SharedKernel.Persistence;

/// <summary>Drops the cached facts of a company's subscription. Call after the change is committed.</summary>
internal interface ISubscriptionAccessCache
{
    Task InvalidateAsync(Guid tenantId, CancellationToken cancellationToken);
}

/// <summary>
/// Answers "may this company use the product right now" on every request. The dates
/// are cached for a short time and judged at the moment of the request, so a
/// subscription ends on time; the short lifetime bounds staleness if an
/// invalidation is lost or races with a read.
/// </summary>
internal sealed class SubscriptionAccess(ISolvixDbContext db, IDistributedCache cache, IOptions<BillingOptions> options, IClock clock)
    : ISubscriptionAccess, ISubscriptionAccessCache
{
    private static readonly DistributedCacheEntryOptions Ttl = new() { AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(30) };

    public async Task<bool> IsActiveAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        var facts = await FindAsync(tenantId, cancellationToken);
        return facts is not null
            && EntitlementEvaluator.EffectiveStatus(facts, clock.UtcNow, TimeSpan.FromDays(options.Value.GracePeriodDays))
                is SubscriptionStatus.Trialing or SubscriptionStatus.Active or SubscriptionStatus.PastDue;
    }

    public Task InvalidateAsync(Guid tenantId, CancellationToken cancellationToken) => cache.RemoveAsync(Key(tenantId), cancellationToken);

    private async Task<SubscriptionDates?> FindAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        if (await cache.GetAsync(Key(tenantId), cancellationToken) is { } cached)
        {
            return JsonSerializer.Deserialize<SubscriptionDates>(cached);
        }

        var facts = await db.Set<Subscription>().AsNoTracking()
            .Where(s => s.TenantId == tenantId)
            .Select(s => new SubscriptionDates(s.Status, s.TrialEndsAtUtc, s.CurrentPeriodEndUtc, s.CancelAtPeriodEnd))
            .FirstOrDefaultAsync(cancellationToken);
        if (facts is not null)
        {
            await cache.SetAsync(Key(tenantId), JsonSerializer.SerializeToUtf8Bytes(facts), Ttl, cancellationToken);
        }

        return facts;
    }

    private static string Key(Guid tenantId) => $"solvix:tenant:{tenantId}:subscription";
}
