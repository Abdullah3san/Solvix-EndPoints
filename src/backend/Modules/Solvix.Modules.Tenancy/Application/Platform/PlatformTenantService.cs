namespace Solvix.Modules.Tenancy.Application.Platform;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Solvix.Modules.Billing.Application;
using Solvix.Modules.Billing.Domain;
using Solvix.Modules.Identity.Application.Provisioning;
using Solvix.Modules.Identity.Domain;
using Solvix.Modules.Organization.Application.Provisioning;
using Solvix.Modules.Tenancy.Application.Directory;
using Solvix.Modules.Tenancy.Domain;
using Solvix.SharedKernel.Abstractions;
using Solvix.SharedKernel.Billing;
using Solvix.SharedKernel.Exceptions;
using Solvix.SharedKernel.Persistence;
using Solvix.SharedKernel.Platform;
using Solvix.SharedKernel.Results;
using Solvix.SharedKernel.Tenancy;

public interface IPlatformTenantService
{
    Task<PlatformSummaryDto> GetSummaryAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<PlanDto>> ListPlansAsync(CancellationToken cancellationToken);

    Task<PagedResult<PlatformCompanyListItem>> ListAsync(string? search, PageRequest page, CancellationToken cancellationToken);

    Task<PlatformCompanyDto> GetAsync(Guid tenantId, CancellationToken cancellationToken);

    Task<SlugAvailabilityResponse> CheckSlugAsync(string slug, CancellationToken cancellationToken);

    Task<CreateCompanyResponse> CreateAsync(CreateCompanyRequest request, CancellationToken cancellationToken);

    Task<PlatformCompanyDto> SuspendAsync(Guid tenantId, CancellationToken cancellationToken);

    Task<PlatformCompanyDto> ReactivateAsync(Guid tenantId, CancellationToken cancellationToken);

    Task<ResetPasswordResponse> ResetPasswordAsync(Guid tenantId, Guid userId, CancellationToken cancellationToken);

    Task<IReadOnlyList<InvoiceDto>> ListInvoicesAsync(Guid tenantId, CancellationToken cancellationToken);

    Task<PagedResult<PlatformAuditEntryDto>> ListAuditAsync(Guid? tenantId, PageRequest page, CancellationToken cancellationToken);
}

/// <summary>
/// The platform owner's view of every company. Companies cannot sign up by
/// themselves: this is the only place one is created. It deliberately works
/// across tenants, so every method enters platform scope first, and every change
/// leaves an entry in the audit trail. Temporary passwords are returned once and
/// never stored or logged.
/// </summary>
internal sealed partial class PlatformTenantService(
    ISolvixDbContext db,
    ITenantContextMutator tenantContextMutator,
    IIdentityProvisioningService identity,
    IOrganizationProvisioningService organization,
    ISubscriptionProvisioner subscriptionProvisioner,
    IEnumerable<ITenantProvisioningStep> provisioningSteps,
    IPlatformSubscriptionReader subscriptions,
    IDeviceUsageReader deviceUsage,
    ITenantDirectoryCache directoryCache,
    IPlatformAuditLog audit,
    IClock clock,
    ILogger<PlatformTenantService> logger) : IPlatformTenantService
{
    private const int EndingSoonDays = 14;
    private const int RecentInvoices = 50;

    public async Task<PlatformSummaryDto> GetSummaryAsync(CancellationToken cancellationToken)
    {
        using var platformScope = tenantContextMutator.BeginPlatformScope();
        var tenants = await db.Set<Tenant>().AsNoTracking().Select(t => new { t.Id, t.Status }).ToListAsync(cancellationToken);
        var current = await subscriptions.FindAsync(null, cancellationToken);
        var devices = await deviceUsage.CountBillableDevicesByTenantAsync([.. tenants.Select(t => t.Id)], cancellationToken);

        int Count(params SubscriptionStatus[] statuses) => tenants.Count(t => statuses.Contains(StatusOf(t.Id)));
        SubscriptionStatus StatusOf(Guid tenantId) => current.TryGetValue(tenantId, out var s) ? s.Status : SubscriptionStatus.Expired;

        var soon = clock.UtcNow.AddDays(EndingSoonDays);
        return new PlatformSummaryDto(
            tenants.Count,
            Count(SubscriptionStatus.Active),
            Count(SubscriptionStatus.Trialing),
            Count(SubscriptionStatus.PastDue),
            Count(SubscriptionStatus.Expired, SubscriptionStatus.Cancelled, SubscriptionStatus.Suspended),
            tenants.Count(t => t.Status == TenantStatus.Suspended),
            current.Values.Count(s => s.Status is SubscriptionStatus.Active or SubscriptionStatus.Trialing && s.CurrentPeriodEndUtc <= soon),
            devices.Values.Sum());
    }

    public async Task<IReadOnlyList<PlanDto>> ListPlansAsync(CancellationToken cancellationToken)
    {
        using var platformScope = tenantContextMutator.BeginPlatformScope();
        return await subscriptions.ListPlansAsync(cancellationToken);
    }

    public async Task<PagedResult<PlatformCompanyListItem>> ListAsync(string? search, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        using var platformScope = tenantContextMutator.BeginPlatformScope();
        var query = db.Set<Tenant>().AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = $"%{EscapeLike(search.Trim())}%";
            query = query.Where(t => EF.Functions.ILike(t.Name, pattern, "\\") || EF.Functions.ILike(t.Slug, pattern, "\\"));
        }

        var total = await query.LongCountAsync(cancellationToken);
        var tenants = await query.OrderBy(t => t.Name).ThenBy(t => t.Id)
            .Skip(page.Skip).Take(page.SafePageSize)
            .ToListAsync(cancellationToken);
        var ids = tenants.Select(t => t.Id).ToList();

        var current = await subscriptions.FindAsync(ids, cancellationToken);
        var devices = await deviceUsage.CountBillableDevicesByTenantAsync(ids, cancellationToken);
        var members = await db.Set<TenantMembership>().IgnoreQueryFilters().AsNoTracking()
            .Where(m => ids.Contains(m.TenantId) && m.IsActive)
            .GroupBy(m => m.TenantId)
            .Select(g => new { TenantId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.TenantId, x => x.Count, cancellationToken);

        // The contact of a company is its longest-standing Super Administrator.
        var administrators = await db.Set<TenantMembership>().IgnoreQueryFilters().AsNoTracking()
            .Where(m => ids.Contains(m.TenantId) && m.IsActive && m.Roles.Any(r => r.Role!.SystemKey == SystemRoles.SuperAdministratorKey))
            .OrderBy(m => m.CreatedAtUtc)
            .Select(m => new { m.TenantId, m.User!.Email })
            .ToListAsync(cancellationToken);
        var owners = administrators.GroupBy(a => a.TenantId).ToDictionary(g => g.Key, g => g.First().Email);

        return new PagedResult<PlatformCompanyListItem>(
            [.. tenants.Select(t => new PlatformCompanyListItem(
                t.Id,
                t.Name,
                t.Slug,
                t.Status,
                t.CreatedAtUtc,
                owners.GetValueOrDefault(t.Id),
                current.GetValueOrDefault(t.Id),
                devices.GetValueOrDefault(t.Id),
                members.GetValueOrDefault(t.Id)))],
            page.SafePage,
            page.SafePageSize,
            total);
    }

    public async Task<PlatformCompanyDto> GetAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        using var platformScope = tenantContextMutator.BeginPlatformScope();
        return await LoadAsync(await RequireAsync(tenantId, cancellationToken), cancellationToken);
    }

    public async Task<SlugAvailabilityResponse> CheckSlugAsync(string slug, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(slug);
        var normalized = slug.Trim().ToLowerInvariant();
        if (!Slug.IsValid(normalized))
        {
            return new SlugAvailabilityResponse(normalized, false);
        }

        using var platformScope = tenantContextMutator.BeginPlatformScope();
        var taken = await db.Set<Tenant>().AnyAsync(t => t.Slug == normalized, cancellationToken);
        return new SlugAvailabilityResponse(normalized, !taken);
    }

    /// <summary>
    /// Creates the company and everything it needs to be usable, atomically: the
    /// tenant, its roles and security policy, its first administrator, the company
    /// profile, a headquarters branch and the subscription.
    /// </summary>
    public async Task<CreateCompanyResponse> CreateAsync(CreateCompanyRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var platformScope = tenantContextMutator.BeginPlatformScope();

        var slug = string.IsNullOrWhiteSpace(request.Slug) ? Slug.FromName(request.CompanyName) : Slug.Normalize(request.Slug);
        if (await db.Set<Tenant>().AnyAsync(t => t.Slug == slug, cancellationToken))
        {
            throw new ConflictException($"The workspace id '{slug}' is already taken.", "slug_taken");
        }

        if (await identity.EmailExistsAsync(request.OwnerEmail, cancellationToken))
        {
            throw new ConflictException("An account with this e-mail address already exists. Use another address for the new company's administrator.", "email_taken");
        }

        var (tenant, owner) = await db.InTransactionAsync(
            async ct =>
            {
                var created = Tenant.Create(request.CompanyName, slug);
                db.Set<Tenant>().Add(created);
                await organization.CreateCompanyProfileAsync(created.Id, request.CompanyName, ct);
                await organization.CreateHeadquartersAsync(created.Id, "Headquarters", ct);
                await subscriptionProvisioner.StartAsync(created.Id, request.Subscription, ct);
                foreach (var step in provisioningSteps)
                {
                    await step.ProvisionAsync(created.Id, ct);
                }

                var credential = await identity.CreateTenantOwnerAsync(created.ToDescriptor(), request.OwnerEmail, request.OwnerDisplayName, ct);
                audit.Record(PlatformAuditActions.CompanyCreated, created.Id, credential.UserId, credential.Email, $"{created.Slug}, plan {request.Subscription.PlanCode}");
                await db.SaveChangesAsync(ct);
                return (created, credential);
            },
            cancellationToken);

        LogCompanyCreated(logger, tenant.Id, tenant.Slug);
        return new CreateCompanyResponse(await LoadAsync(tenant, cancellationToken), owner.Email, owner.TemporaryPassword);
    }

    public Task<PlatformCompanyDto> SuspendAsync(Guid tenantId, CancellationToken cancellationToken) =>
        ChangeStatusAsync(tenantId, TenantStatus.Suspended, cancellationToken);

    public Task<PlatformCompanyDto> ReactivateAsync(Guid tenantId, CancellationToken cancellationToken) =>
        ChangeStatusAsync(tenantId, TenantStatus.Active, cancellationToken);

    public async Task<ResetPasswordResponse> ResetPasswordAsync(Guid tenantId, Guid userId, CancellationToken cancellationToken)
    {
        using var platformScope = tenantContextMutator.BeginPlatformScope();
        await RequireAsync(tenantId, cancellationToken);

        // The account must belong to THIS company, so the audit entry always names where the request came from.
        if (!await db.Set<TenantMembership>().IgnoreQueryFilters().AnyAsync(m => m.TenantId == tenantId && m.UserId == userId, cancellationToken))
        {
            throw new NotFoundException("Member", userId);
        }

        var credential = await db.InTransactionAsync(
            async ct =>
            {
                var reset = await identity.ResetPasswordAsync(userId, ct);
                audit.Record(PlatformAuditActions.MemberPasswordReset, tenantId, reset.UserId, reset.Email);
                await db.SaveChangesAsync(ct);
                return reset;
            },
            cancellationToken);

        identity.NotifyPasswordReset(credential);
        LogPasswordReset(logger, tenantId, userId);
        return new ResetPasswordResponse(credential.UserId, credential.Email, credential.TemporaryPassword, credential.CompanyCount);
    }

    public async Task<IReadOnlyList<InvoiceDto>> ListInvoicesAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        using var platformScope = tenantContextMutator.BeginPlatformScope();
        await RequireAsync(tenantId, cancellationToken);
        return await subscriptions.ListRecentInvoicesAsync(tenantId, RecentInvoices, cancellationToken);
    }

    public async Task<PagedResult<PlatformAuditEntryDto>> ListAuditAsync(Guid? tenantId, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        using var platformScope = tenantContextMutator.BeginPlatformScope();

        // Matches the filter of ix_auth_audit_events_platform, so the many sign-in events of the companies are never read.
        var events = db.Set<AuthAuditEvent>().IgnoreQueryFilters().AsNoTracking().Where(e => EF.Functions.Like(e.EventType, "platform.%"));
        if (tenantId is { } id)
        {
            events = events.Where(e => e.TenantId == id);
        }

        var total = await events.LongCountAsync(cancellationToken);
        var items = await (
                from e in events
                join actor in db.Set<User>() on e.ActorUserId equals actor.Id into actors
                from actor in actors.DefaultIfEmpty()
                join tenant in db.Set<Tenant>() on e.TenantId equals tenant.Id into tenants
                from tenant in tenants.DefaultIfEmpty()
                orderby e.OccurredAtUtc descending, e.Id descending
                select new PlatformAuditEntryDto(
                    e.Id, e.OccurredAtUtc, e.EventType, e.Outcome, actor.Email, e.TenantId, tenant.Name, e.Email, e.IpAddress, e.Detail))
            .Skip(page.Skip).Take(page.SafePageSize)
            .ToListAsync(cancellationToken);
        return new PagedResult<PlatformAuditEntryDto>(items, page.SafePage, page.SafePageSize, total);
    }

    private static string EscapeLike(string value) => value
        .Replace("\\", "\\\\", StringComparison.Ordinal)
        .Replace("%", "\\%", StringComparison.Ordinal)
        .Replace("_", "\\_", StringComparison.Ordinal);

    private async Task<Tenant> RequireAsync(Guid tenantId, CancellationToken cancellationToken) =>
        await db.Set<Tenant>().FirstOrDefaultAsync(t => t.Id == tenantId, cancellationToken) ?? throw new NotFoundException("Company", tenantId);

    /// <summary>Suspending shuts out everyone in the company, and its devices, from the next request on. No data is removed.</summary>
    private async Task<PlatformCompanyDto> ChangeStatusAsync(Guid tenantId, TenantStatus status, CancellationToken cancellationToken)
    {
        using var platformScope = tenantContextMutator.BeginPlatformScope();
        var tenant = await RequireAsync(tenantId, cancellationToken);
        if (tenant.Status != status)
        {
            if (status == TenantStatus.Suspended)
            {
                tenant.Suspend(clock.UtcNow);
                audit.Record(PlatformAuditActions.CompanySuspended, tenant.Id);
            }
            else
            {
                tenant.Reactivate();
                audit.Record(PlatformAuditActions.CompanyReactivated, tenant.Id);
            }

            await db.SaveChangesAsync(cancellationToken);
        }

        // Also when nothing changed: repeating the action must be able to repair a cache entry that was not cleared.
        await directoryCache.InvalidateAsync(tenant.Id, tenant.Slug, cancellationToken);
        return await LoadAsync(tenant, cancellationToken);
    }

    private async Task<PlatformCompanyDto> LoadAsync(Tenant tenant, CancellationToken cancellationToken)
    {
        var current = await subscriptions.FindAsync([tenant.Id], cancellationToken);
        var devices = await deviceUsage.CountBillableDevicesByTenantAsync([tenant.Id], cancellationToken);
        var members = await db.Set<TenantMembership>().IgnoreQueryFilters().AsNoTracking()
            .Where(m => m.TenantId == tenant.Id)
            .OrderBy(m => m.CreatedAtUtc)
            .Select(m => new PlatformMemberDto(
                m.UserId,
                m.User!.Email,
                m.User.DisplayName,
                m.Roles.Select(r => r.Role!.Name).OrderBy(n => n).ToList(),
                m.IsActive && m.User.IsActive,
                m.User.MustChangePassword,
                m.User.MfaEnabledAtUtc != null,
                m.User.IsPlatformAdmin,
                m.User.LastLoginAtUtc,
                db.Set<TenantMembership>().Count(other => other.UserId == m.UserId && other.IsActive)))
            .ToListAsync(cancellationToken);

        return new PlatformCompanyDto(
            tenant.Id,
            tenant.Name,
            tenant.Slug,
            tenant.Status,
            tenant.CreatedAtUtc,
            tenant.SuspendedAtUtc,
            current.GetValueOrDefault(tenant.Id),
            devices.GetValueOrDefault(tenant.Id),
            members);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Company {TenantId} ({Slug}) created by the platform owner")]
    private static partial void LogCompanyCreated(ILogger logger, Guid tenantId, string slug);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The platform owner reset the password of user {UserId} in company {TenantId}")]
    private static partial void LogPasswordReset(ILogger logger, Guid tenantId, Guid userId);
}
