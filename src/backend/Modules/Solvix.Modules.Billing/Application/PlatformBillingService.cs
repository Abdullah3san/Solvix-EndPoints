namespace Solvix.Modules.Billing.Application;

using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Solvix.Modules.Billing.Configuration;
using Solvix.Modules.Billing.Domain;
using Solvix.SharedKernel.Abstractions;
using Solvix.SharedKernel.Exceptions;
using Solvix.SharedKernel.Persistence;
using Solvix.SharedKernel.Platform;
using Solvix.SharedKernel.Tenancy;

/// <summary>
/// Platform-operator actions that tenants cannot perform themselves: negotiated (Enterprise) terms, confirming
/// an offline payment, suspension, tax rate. Every action names one tenant explicitly and runs inside a scope
/// bound to THAT tenant, so row-level security still applies; nothing here iterates across tenants. Each change is
/// recorded in the audit trail in the same transaction, whether it came from the owner console or the operator key.
/// </summary>
public interface IPlatformBillingService
{
    Task<SubscriptionDto> ConfigureSubscriptionAsync(Guid tenantId, OperatorConfigureSubscriptionRequest request, CancellationToken cancellationToken);

    /// <summary>Replaces the company's terms: a new trial or a paid period. Also brings back a cancelled, expired or suspended subscription.</summary>
    Task<SubscriptionDto> SetTermsAsync(Guid tenantId, SubscriptionTerms terms, CancellationToken cancellationToken);

    /// <summary>Ends the subscription now, without waiting for the period end or the grace period.</summary>
    Task EndSubscriptionAsync(Guid tenantId, CancellationToken cancellationToken);

    Task<InvoiceDto> MarkInvoicePaidAsync(Guid tenantId, Guid invoiceId, OperatorMarkPaidRequest request, CancellationToken cancellationToken);

    Task SuspendAsync(Guid tenantId, OperatorSuspendRequest request, CancellationToken cancellationToken);

    Task ReactivateAsync(Guid tenantId, CancellationToken cancellationToken);

    Task SetTaxRateAsync(Guid tenantId, OperatorTaxRateRequest request, CancellationToken cancellationToken);
}

internal sealed class PlatformBillingService(ITenantScopeFactory scopes, ITenantDirectory tenants, IOptions<BillingOptions> options, IClock clock) : IPlatformBillingService
{
    public Task<SubscriptionDto> ConfigureSubscriptionAsync(Guid tenantId, OperatorConfigureSubscriptionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        return SetTermsAsync(
            tenantId,
            new SubscriptionTerms(request.PlanCode, IsTrial: false, request.Interval, request.DeviceLimit, request.UnitPriceMinor, request.PeriodEndUtc),
            cancellationToken);
    }

    public async Task<SubscriptionDto> SetTermsAsync(Guid tenantId, SubscriptionTerms terms, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(terms);
        await using var scope = await OpenAsync(tenantId, cancellationToken);
        var db = scope.ServiceProvider.GetRequiredService<ISolvixDbContext>();
        var current = await db.Set<Subscription>().FirstOrDefaultAsync(cancellationToken);
        var before = current is null ? "none" : Describe(current);
        var (subscription, plan) = await scope.ServiceProvider.GetRequiredService<SubscriptionTermsApplier>().ApplyAsync(tenantId, current, terms, cancellationToken);
        await CommitAsync(scope, tenantId, PlatformAuditActions.SubscriptionChanged, $"{before} -> {Describe(subscription)}", cancellationToken);
        return BillingMapper.ToDto(subscription, plan.Name, clock.UtcNow, TimeSpan.FromDays(options.Value.GracePeriodDays));
    }

    public async Task EndSubscriptionAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        await using var scope = await OpenAsync(tenantId, cancellationToken);
        var db = scope.ServiceProvider.GetRequiredService<ISolvixDbContext>();
        var subscription = await db.Set<Subscription>().FirstOrDefaultAsync(cancellationToken) ?? throw new NotFoundException("Subscription", tenantId);
        if (subscription.Status == SubscriptionStatus.Cancelled)
        {
            return;
        }

        var before = Describe(subscription);
        subscription.MarkCancelled(clock.UtcNow);
        db.Set<SubscriptionEvent>().Add(SubscriptionEvent.Create(tenantId, SubscriptionEventType.Cancelled, ActorKind.Operator, null, "ended by the operator", clock.UtcNow));
        await CommitAsync(scope, tenantId, PlatformAuditActions.SubscriptionEnded, before, cancellationToken);
    }

    public async Task<InvoiceDto> MarkInvoicePaidAsync(Guid tenantId, Guid invoiceId, OperatorMarkPaidRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await using var scope = await OpenAsync(tenantId, cancellationToken);
        var db = scope.ServiceProvider.GetRequiredService<ISolvixDbContext>();
        var settlement = scope.ServiceProvider.GetRequiredService<SettlementService>();

        // The invoice is looked up under this tenant's scope: an id from another tenant simply does not exist here.
        var invoice = await db.Set<Invoice>().AsNoTracking().FirstOrDefaultAsync(i => i.Id == invoiceId, cancellationToken) ?? throw new NotFoundException("Invoice", invoiceId);
        var outcome = await db.InTransactionAsync(
            async ct =>
            {
                var result = await settlement.SettleAsync(invoiceId, "manual", $"manual:{invoiceId:N}:{request.Reference}", invoice.TotalMinor, invoice.Currency, ActorKind.Operator, ct);
                if (result == SettlementOutcome.Settled)
                {
                    scope.ServiceProvider.GetRequiredService<IPlatformAuditLog>()
                        .Record(PlatformAuditActions.InvoicePaid, tenantId, detail: $"{invoice.Number}, reference {request.Reference}");
                }

                await db.SaveChangesAsync(ct);
                return result;
            },
            cancellationToken);
        await InvalidateAccessAsync(scope, tenantId, cancellationToken);
        if (outcome is SettlementOutcome.InvoiceVoid or SettlementOutcome.AmountMismatch)
        {
            throw new ConflictException("The invoice cannot be settled.", "invoice_not_open");
        }

        var paid = await db.Set<Invoice>().AsNoTracking().FirstAsync(i => i.Id == invoiceId, cancellationToken);
        return BillingMapper.ToDto(paid);
    }

    public async Task SuspendAsync(Guid tenantId, OperatorSuspendRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await using var scope = await OpenAsync(tenantId, cancellationToken);
        var db = scope.ServiceProvider.GetRequiredService<ISolvixDbContext>();
        var subscription = await db.Set<Subscription>().FirstOrDefaultAsync(cancellationToken) ?? throw new NotFoundException("Subscription", tenantId);
        subscription.Suspend(request.Reason!);
        db.Set<SubscriptionEvent>().Add(SubscriptionEvent.Create(tenantId, SubscriptionEventType.Suspended, ActorKind.Operator, null, request.Reason, clock.UtcNow));
        await CommitAsync(scope, tenantId, PlatformAuditActions.SubscriptionSuspended, request.Reason, cancellationToken);
    }

    public async Task ReactivateAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        await using var scope = await OpenAsync(tenantId, cancellationToken);
        var db = scope.ServiceProvider.GetRequiredService<ISolvixDbContext>();
        var subscription = await db.Set<Subscription>().FirstOrDefaultAsync(cancellationToken) ?? throw new NotFoundException("Subscription", tenantId);
        if (subscription.Status != SubscriptionStatus.Suspended)
        {
            throw new ConflictException("The subscription is not suspended.", "subscription_not_suspended");
        }

        subscription.Reactivate();
        db.Set<SubscriptionEvent>().Add(SubscriptionEvent.Create(tenantId, SubscriptionEventType.Reactivated, ActorKind.Operator, null, null, clock.UtcNow));
        await CommitAsync(scope, tenantId, PlatformAuditActions.SubscriptionReactivated, null, cancellationToken);
    }

    public async Task SetTaxRateAsync(Guid tenantId, OperatorTaxRateRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        await using var scope = await OpenAsync(tenantId, cancellationToken);
        var db = scope.ServiceProvider.GetRequiredService<ISolvixDbContext>();
        var subscription = await db.Set<Subscription>().FirstOrDefaultAsync(cancellationToken) ?? throw new NotFoundException("Subscription", tenantId);
        subscription.SetTaxRate(request.TaxRateBasisPoints);
        await CommitAsync(
            scope,
            tenantId,
            PlatformAuditActions.TaxRateChanged,
            request.TaxRateBasisPoints is { } rate ? $"{rate} basis points" : "platform default",
            cancellationToken);
    }

    private async Task<AsyncServiceScope> OpenAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        var tenant = await tenants.FindByIdAsync(tenantId, cancellationToken) ?? throw new NotFoundException("Tenant", tenantId);
        return scopes.CreateScope(tenant.Id, tenant.Slug);
    }

    /// <summary>Saves the change with its audit entry in one step, then makes it apply to the company's next request.</summary>
    private static async Task CommitAsync(AsyncServiceScope scope, Guid tenantId, string action, string? detail, CancellationToken cancellationToken)
    {
        scope.ServiceProvider.GetRequiredService<IPlatformAuditLog>().Record(action, tenantId, detail: detail);
        await scope.ServiceProvider.GetRequiredService<ISolvixDbContext>().SaveChangesAsync(cancellationToken);
        await InvalidateAccessAsync(scope, tenantId, cancellationToken);
    }

    private static Task InvalidateAccessAsync(AsyncServiceScope scope, Guid tenantId, CancellationToken cancellationToken) =>
        scope.ServiceProvider.GetRequiredService<ISubscriptionAccessCache>().InvalidateAsync(tenantId, cancellationToken);

    private static string Describe(Subscription s) =>
        string.Create(CultureInfo.InvariantCulture, $"{s.PlanCode} {s.Status}, {s.DeviceLimit} devices, until {s.CurrentPeriodEndUtc:yyyy-MM-dd}");
}
