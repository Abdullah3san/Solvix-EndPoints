namespace Solvix.Modules.Billing.Application;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Solvix.Modules.Billing.Configuration;
using Solvix.Modules.Billing.Domain;
using Solvix.SharedKernel.Abstractions;
using Solvix.SharedKernel.Exceptions;
using Solvix.SharedKernel.Persistence;

/// <summary>
/// Turns the terms agreed with a company into its subscription. Shared by creating a
/// company and changing its terms later, so both read the catalog and check the terms alike.
/// Adds to the unit of work; the caller saves.
/// </summary>
internal sealed class SubscriptionTermsApplier(ISolvixDbContext db, IOptions<BillingOptions> options, IClock clock)
{
    /// <param name="current">The company's subscription, or null when it has none yet.</param>
    public async Task<(Subscription Subscription, Plan Plan)> ApplyAsync(Guid tenantId, Subscription? current, SubscriptionTerms terms, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(terms);
        var now = clock.UtcNow;
        var code = terms.PlanCode!.Trim().ToLowerInvariant();
        var plan = await db.Set<Plan>().AsNoTracking().FirstOrDefaultAsync(p => p.Code == code && p.IsActive, cancellationToken) ?? throw new NotFoundException("Plan", code);
        var limit = terms.DeviceLimit ?? plan.DeviceLimit ?? throw new ValidationException("deviceLimit", "An explicit device limit is required for a custom plan.");
        var price = terms.IsTrial
            ? 0
            : terms.UnitPriceMinor ?? plan.PriceFor(terms.Interval) ?? throw new ValidationException("unitPriceMinor", "An explicit price is required for this plan.");
        var end = terms.PeriodEndUtc ?? (terms.IsTrial ? now.AddDays(options.Value.TrialDays) : Subscription.AddInterval(now, terms.Interval));
        if (end <= now)
        {
            throw new ValidationException("periodEndUtc", "The period must end in the future.");
        }

        var subscription = current;
        if (subscription is null)
        {
            subscription = Subscription.For(tenantId);
            db.Set<Subscription>().Add(subscription);
        }

        if (terms.IsTrial)
        {
            subscription.ConfigureTrial(plan, limit, now, end);
        }
        else
        {
            subscription.ConfigureNegotiated(plan, terms.Interval, limit, price, now, end);
        }

        db.Set<SubscriptionEvent>().Add(SubscriptionEvent.Create(
            tenantId,
            terms.IsTrial ? SubscriptionEventType.TrialStarted : SubscriptionEventType.EnterpriseConfigured,
            ActorKind.Operator,
            null,
            $"{plan.Code}: {limit} devices, {price} minor/period until {end:O}",
            now));
        return (subscription, plan);
    }
}

/// <summary>Creates the first subscription of a new company, inside the transaction that creates the company (platform scope).</summary>
public interface ISubscriptionProvisioner
{
    Task StartAsync(Guid tenantId, SubscriptionTerms terms, CancellationToken cancellationToken);
}

internal sealed class SubscriptionProvisioner(SubscriptionTermsApplier applier) : ISubscriptionProvisioner
{
    public Task StartAsync(Guid tenantId, SubscriptionTerms terms, CancellationToken cancellationToken) =>
        applier.ApplyAsync(tenantId, current: null, terms, cancellationToken);
}
