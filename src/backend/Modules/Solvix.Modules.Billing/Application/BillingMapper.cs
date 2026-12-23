namespace Solvix.Modules.Billing.Application;

using Solvix.Modules.Billing.Domain;

/// <summary>Entity to API shape, the same for the company's own view and the owner console.</summary>
internal static class BillingMapper
{
    public static SubscriptionDto ToDto(Subscription subscription, string planName, DateTimeOffset now, TimeSpan grace)
    {
        var status = EntitlementEvaluator.EffectiveStatus(subscription, now, grace);
        var entitlement = EntitlementEvaluator.Evaluate(subscription, now, grace);
        DateTimeOffset? graceEnds = status == SubscriptionStatus.PastDue ? subscription.CurrentPeriodEndUtc + grace : null;
        return new SubscriptionDto(
            subscription.PlanCode, planName, status, subscription.Interval, subscription.DeviceLimit, subscription.UnitPriceMinor, subscription.Currency,
            subscription.TrialEndsAtUtc, subscription.CurrentPeriodStartUtc, subscription.CurrentPeriodEndUtc, graceEnds, subscription.CancelAtPeriodEnd,
            subscription.PendingPlanCode, subscription.PendingInterval, entitlement.IsEntitled, entitlement.DenyCode, entitlement.DenyMessage);
    }

    public static InvoiceDto ToDto(Invoice i) =>
        new(i.Id, i.Number, i.Status, i.Purpose, i.Currency, i.SubtotalMinor, i.TaxMinor, i.TotalMinor, i.IssuedAtUtc, i.DueAtUtc, i.PaidAtUtc, i.PeriodStartUtc, i.PeriodEndUtc, i.TermsPlanCode, i.TermsInterval);
}
