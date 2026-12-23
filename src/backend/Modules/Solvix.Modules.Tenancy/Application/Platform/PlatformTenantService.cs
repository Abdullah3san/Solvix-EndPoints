namespace Solvix.Modules.Tenancy.Application.Platform;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Solvix.Modules.Identity.Application.Provisioning;
using Solvix.Modules.Identity.Domain;
using Solvix.Modules.Organization.Application.Provisioning;
using Solvix.Modules.Organization.Domain;
using Solvix.Modules.Tenancy.Application.Directory;
using Solvix.Modules.Tenancy.Domain;
using Solvix.SharedKernel.Abstractions;
using Solvix.SharedKernel.Exceptions;
using Solvix.SharedKernel.Identity;
using Solvix.SharedKernel.Persistence;
using Solvix.SharedKernel.Results;
using Solvix.SharedKernel.Tenancy;

public interface IPlatformTenantService
{
    Task<PlatformSummaryDto> GetSummaryAsync(CancellationToken cancellationToken);

    Task<PagedResult<PlatformTenantListItem>> ListAsync(string? search, PageRequest page, CancellationToken cancellationToken);

    Task<PlatformTenantDetail> GetAsync(Guid tenantId, CancellationToken cancellationToken);

    Task<CreateCompanyResponse> CreateAsync(CreateCompanyRequest request, CancellationToken cancellationToken);

    Task<PlatformTenantDetail> UpdateSubscriptionAsync(Guid tenantId, UpdateSubscriptionRequest request, CancellationToken cancellationToken);

    Task<PlatformTenantDetail> SuspendAsync(Guid tenantId, CancellationToken cancellationToken);

    Task<PlatformTenantDetail> ReactivateAsync(Guid tenantId, CancellationToken cancellationToken);

    Task<ResetPasswordResponse> ResetPasswordAsync(Guid tenantId, Guid userId, CancellationToken cancellationToken);

    Task<SlugAvailabilityResponse> CheckSlugAsync(string slug, CancellationToken cancellationToken);

    Task<PagedResult<AuditEntryDto>> ListAuditAsync(Guid? tenantId, PageRequest page, CancellationToken cancellationToken);
}

/// <summary>
/// The platform owner's view of every company: onboarding (invite-only), subscription terms,
/// suspension and password resets. This is the one place that deliberately works across tenants,
/// so every method enters platform scope (the audited RLS escape hatch) first and every state
/// change leaves a row in the audit trail. Secrets (temporary passwords) are returned once and
/// never stored or logged.
/// </summary>
internal sealed partial class PlatformTenantService(
    ISolvixDbContext db,
    ITenantContextMutator tenantContextMutator,
    IUserProvisioningService users,
    IOrganizationProvisioningService organization,
    IDeviceUsageReader deviceUsage,
    ITenantDirectoryCache directoryCache,
    ICurrentUser currentUser,
    IClock clock,
    ILogger<PlatformTenantService> logger) : IPlatformTenantService
{
    public async Task<PlatformSummaryDto> GetSummaryAsync(CancellationToken cancellationToken)
    {
        using var platformScope = tenantContextMutator.BeginPlatformScope();
        var now = clock.UtcNow;
        var tenants = await db.Set<Tenant>().AsNoTracking().Select(t => new { t.Id, t.Status }).ToListAsync(cancellationToken);
        var subscriptions = (await db.Set<TenantSubscription>().AsNoTracking().ToListAsync(cancellationToken))
            .ToDictionary(s => s.TenantId);
        var devices = await deviceUsage.CountDevicesAsync(tenants.Select(t => t.Id).ToList(), cancellationToken);

        int active = 0, trial = 0, grace = 0, expired = 0, canceled = 0, suspended = 0, expiringSoon = 0;
        foreach (var tenant in tenants)
        {
            if (tenant.Status == TenantStatus.Suspended)
            {
                suspended++;
            }

            if (!subscriptions.TryGetValue(tenant.Id, out var subscription))
            {
                continue;
            }

            switch (subscription.StateAt(now))
            {
                case SubscriptionState.Active: active++; break;
                case SubscriptionState.Trial: trial++; break;
                case SubscriptionState.GracePeriod: grace++; break;
                case SubscriptionState.Expired: expired++; break;
                case SubscriptionState.Canceled: canceled++; break;
                default: break;
            }

            if (subscription.ExpiresAtUtc is { } expires && expires > now && expires <= now.AddDays(14)
                && subscription.Status != SubscriptionStatus.Canceled)
            {
                expiringSoon++;
            }
        }

        return new PlatformSummaryDto(tenants.Count, active, trial, grace, expired, canceled, suspended, expiringSoon, devices.Values.Sum());
    }

    public async Task<PagedResult<PlatformTenantListItem>> ListAsync(string? search, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        using var platformScope = tenantContextMutator.BeginPlatformScope();
        var now = clock.UtcNow;

        var query = db.Set<Tenant>().AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = $"%{EscapeLike(search.Trim())}%";
            query = query.Where(t => EF.Functions.ILike(t.Name, pattern, "\\") || EF.Functions.ILike(t.Slug, pattern, "\\"));
        }

        var total = await query.LongCountAsync(cancellationToken);
        var tenants = await query.OrderBy(t => t.Name).ThenBy(t => t.Id)
            .Skip(page.Skip).Take(page.SafePageSize).ToListAsync(cancellationToken);
        var ids = tenants.Select(t => t.Id).ToList();

        var subscriptions = (await db.Set<TenantSubscription>().AsNoTracking().Where(s => ids.Contains(s.TenantId)).ToListAsync(cancellationToken))
            .ToDictionary(s => s.TenantId);
        var devices = await deviceUsage.CountDevicesAsync(ids, cancellationToken);
        var members = (await db.Set<TenantMembership>().IgnoreQueryFilters().AsNoTracking()
                .Where(m => ids.Contains(m.TenantId) && m.IsActive)
                .GroupBy(m => m.TenantId)
                .Select(g => new { TenantId = g.Key, Count = g.Count() })
                .ToListAsync(cancellationToken))
            .ToDictionary(x => x.TenantId, x => x.Count);
        var owners = await db.Set<TenantMembership>().IgnoreQueryFilters().AsNoTracking()
            .Where(m => ids.Contains(m.TenantId) && m.IsActive && m.Role == TenantRole.Owner)
            .OrderBy(m => m.CreatedAtUtc)
            .Select(m => new { m.TenantId, m.User!.Email })
            .ToListAsync(cancellationToken);
        var ownerByTenant = owners.GroupBy(o => o.TenantId).ToDictionary(g => g.Key, g => g.First().Email);

        var items = tenants.Select(t => new PlatformTenantListItem(
            t.Id,
            t.Name,
            t.Slug,
            t.Status,
            t.CreatedAtUtc,
            ownerByTenant.GetValueOrDefault(t.Id),
            subscriptions.TryGetValue(t.Id, out var s) ? SubscriptionDto.From(s, now) : null,
            devices.GetValueOrDefault(t.Id),
            members.GetValueOrDefault(t.Id))).ToList();
        return new PagedResult<PlatformTenantListItem>(items, page.SafePage, page.SafePageSize, total);
    }

    public async Task<PlatformTenantDetail> GetAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        using var platformScope = tenantContextMutator.BeginPlatformScope();
        return await LoadDetailAsync(await RequireTenantAsync(tenantId, track: false, cancellationToken), cancellationToken);
    }

    public async Task<CreateCompanyResponse> CreateAsync(CreateCompanyRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var platformScope = tenantContextMutator.BeginPlatformScope();

        var plan = SubscriptionPlans.Require(request.PlanCode);
        var slug = string.IsNullOrWhiteSpace(request.Slug)
            ? Slug.FromName(request.CompanyName)
            : Slug.Normalize(request.Slug);

        if (await db.Set<Tenant>().AnyAsync(t => t.Slug == slug, cancellationToken))
        {
            throw new ConflictException($"The workspace id '{slug}' is already taken.");
        }

        if (await users.EmailExistsAsync(request.OwnerEmail, cancellationToken))
        {
            throw new ConflictException("An account with this e-mail address already exists.");
        }

        var now = clock.UtcNow;
        var isTrial = plan.Code == SubscriptionPlans.Trial;
        var expires = request.ExpiresAtUtc ?? (isTrial ? now.AddDays(SubscriptionPlans.DefaultTrialDays) : null);
        var temporaryPassword = TemporaryPassword.Generate();

        var strategy = db.Database.CreateExecutionStrategy();
        var tenant = await strategy.ExecuteAsync(async ct =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync(ct);

            var created = Tenant.Create(request.CompanyName, slug);
            db.Set<Tenant>().Add(created);

            var owner = await users.CreateUserWithTemporaryPasswordAsync(request.OwnerEmail, request.OwnerDisplayName, temporaryPassword, ct);
            await users.AddMembershipAsync(created.Id, owner.Id, TenantRole.Owner, ct);
            await organization.CreateCompanyProfileAsync(created.Id, request.CompanyName, ct);
            await organization.CreateHeadquartersAsync(created.Id, "Headquarters", ct);
            db.Set<TenantSubscription>().Add(TenantSubscription.Create(
                created.Id,
                plan.Code,
                isTrial ? SubscriptionStatus.Trial : SubscriptionStatus.Active,
                now,
                expires,
                SubscriptionPlans.DefaultGraceDays,
                request.MaxDevices,
                request.MaxUsers,
                request.Notes));
            Audit(PlatformAuditActions.TenantCreated, created, request.OwnerEmail, $"plan={plan.Code}");

            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return created;
        }, cancellationToken);

        LogCompanyCreated(logger, tenant.Id, tenant.Slug, plan.Code);
        var detail = await LoadDetailAsync(tenant, cancellationToken);
        return new CreateCompanyResponse(detail, request.OwnerEmail.Trim(), temporaryPassword);
    }

    public async Task<PlatformTenantDetail> UpdateSubscriptionAsync(Guid tenantId, UpdateSubscriptionRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var platformScope = tenantContextMutator.BeginPlatformScope();
        var tenant = await RequireTenantAsync(tenantId, track: false, cancellationToken);
        var subscription = await db.Set<TenantSubscription>().FirstOrDefaultAsync(s => s.TenantId == tenantId, cancellationToken);

        var before = subscription is null ? "none" : Describe(subscription);
        if (subscription is null)
        {
            subscription = TenantSubscription.Create(
                tenantId, request.PlanCode, request.Status, clock.UtcNow, request.ExpiresAtUtc, request.GraceDays, request.MaxDevices, request.MaxUsers, request.Notes);
            db.Set<TenantSubscription>().Add(subscription);
        }
        else
        {
            subscription.Apply(request.PlanCode, request.Status, request.ExpiresAtUtc, request.GraceDays, request.MaxDevices, request.MaxUsers, request.Notes);
        }

        Audit(PlatformAuditActions.SubscriptionChanged, tenant, null, $"{before} -> {Describe(subscription)}");
        await db.SaveChangesAsync(cancellationToken);
        await directoryCache.InvalidateAsync(tenant.Id, tenant.Slug, cancellationToken);
        return await LoadDetailAsync(tenant, cancellationToken);
    }

    public async Task<PlatformTenantDetail> SuspendAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        using var platformScope = tenantContextMutator.BeginPlatformScope();
        var tenant = await RequireTenantAsync(tenantId, track: true, cancellationToken);
        tenant.Suspend(clock.UtcNow);
        Audit(PlatformAuditActions.TenantSuspended, tenant, null, null);
        await db.SaveChangesAsync(cancellationToken);
        await directoryCache.InvalidateAsync(tenant.Id, tenant.Slug, cancellationToken);
        return await LoadDetailAsync(tenant, cancellationToken);
    }

    public async Task<PlatformTenantDetail> ReactivateAsync(Guid tenantId, CancellationToken cancellationToken)
    {
        using var platformScope = tenantContextMutator.BeginPlatformScope();
        var tenant = await RequireTenantAsync(tenantId, track: true, cancellationToken);
        tenant.Reactivate();
        Audit(PlatformAuditActions.TenantReactivated, tenant, null, null);
        await db.SaveChangesAsync(cancellationToken);
        await directoryCache.InvalidateAsync(tenant.Id, tenant.Slug, cancellationToken);
        return await LoadDetailAsync(tenant, cancellationToken);
    }

    public async Task<ResetPasswordResponse> ResetPasswordAsync(Guid tenantId, Guid userId, CancellationToken cancellationToken)
    {
        using var platformScope = tenantContextMutator.BeginPlatformScope();
        var tenant = await RequireTenantAsync(tenantId, track: false, cancellationToken);

        // The user must belong to THIS company: the dashboard cannot be used to reset arbitrary accounts.
        var isMember = await db.Set<TenantMembership>().IgnoreQueryFilters()
            .AnyAsync(m => m.TenantId == tenantId && m.UserId == userId, cancellationToken);
        if (!isMember)
        {
            throw new NotFoundException("Member", userId);
        }

        var target = await db.Set<User>().FirstOrDefaultAsync(u => u.Id == userId, cancellationToken)
            ?? throw new NotFoundException("User", userId);
        if (target.IsPlatformAdmin)
        {
            throw new ForbiddenException("The platform owner's password cannot be reset from the dashboard.");
        }

        var temporaryPassword = TemporaryPassword.Generate();
        await users.ResetToTemporaryPasswordAsync(userId, temporaryPassword, cancellationToken);
        Audit(PlatformAuditActions.PasswordReset, tenant, target.Email, null);
        await db.SaveChangesAsync(cancellationToken);

        var workspaces = await db.Set<TenantMembership>().IgnoreQueryFilters()
            .CountAsync(m => m.UserId == userId && m.IsActive, cancellationToken);
        LogPasswordReset(logger, tenantId, userId);
        return new ResetPasswordResponse(target.Id, target.Email, temporaryPassword, workspaces);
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

    public async Task<PagedResult<AuditEntryDto>> ListAuditAsync(Guid? tenantId, PageRequest page, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(page);
        var query = db.Set<PlatformAuditEntry>().AsNoTracking();
        if (tenantId is { } id)
        {
            query = query.Where(a => a.TenantId == id);
        }

        var total = await query.LongCountAsync(cancellationToken);
        var items = await query.OrderByDescending(a => a.CreatedAtUtc).ThenByDescending(a => a.Id)
            .Skip(page.Skip).Take(page.SafePageSize)
            .Select(a => new AuditEntryDto(a.Id, a.CreatedAtUtc, a.ActorEmail, a.Action, a.TenantId, a.TenantName, a.TargetEmail, a.Detail))
            .ToListAsync(cancellationToken);
        return new PagedResult<AuditEntryDto>(items, page.SafePage, page.SafePageSize, total);
    }

    private async Task<Tenant> RequireTenantAsync(Guid tenantId, bool track, CancellationToken cancellationToken)
    {
        var query = track ? db.Set<Tenant>() : db.Set<Tenant>().AsNoTracking();
        return await query.FirstOrDefaultAsync(t => t.Id == tenantId, cancellationToken)
            ?? throw new NotFoundException("Company", tenantId);
    }

    private async Task<PlatformTenantDetail> LoadDetailAsync(Tenant tenant, CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var subscription = await db.Set<TenantSubscription>().AsNoTracking().FirstOrDefaultAsync(s => s.TenantId == tenant.Id, cancellationToken);
        var devices = await deviceUsage.CountDevicesAsync([tenant.Id], cancellationToken);
        var branches = await db.Set<Branch>().IgnoreQueryFilters().AsNoTracking().CountAsync(b => b.TenantId == tenant.Id && b.IsActive, cancellationToken);

        var memberships = await db.Set<TenantMembership>().IgnoreQueryFilters().AsNoTracking()
            .Include(m => m.User)
            .Where(m => m.TenantId == tenant.Id)
            .OrderBy(m => m.CreatedAtUtc)
            .ToListAsync(cancellationToken);
        var userIds = memberships.Select(m => m.UserId).ToList();
        var workspaceCounts = (await db.Set<TenantMembership>().IgnoreQueryFilters().AsNoTracking()
                .Where(m => userIds.Contains(m.UserId) && m.IsActive)
                .GroupBy(m => m.UserId)
                .Select(g => new { UserId = g.Key, Count = g.Count() })
                .ToListAsync(cancellationToken))
            .ToDictionary(x => x.UserId, x => x.Count);

        var members = memberships.Select(m => new PlatformMemberDto(
            m.UserId,
            m.User!.Email,
            m.User.DisplayName,
            m.Role,
            m.IsActive && m.User.IsActive,
            m.User.MustChangePassword,
            m.User.LastLoginAtUtc,
            workspaceCounts.GetValueOrDefault(m.UserId))).ToList();

        return new PlatformTenantDetail(
            tenant.Id,
            tenant.Name,
            tenant.Slug,
            tenant.Status,
            tenant.CreatedAtUtc,
            tenant.SuspendedAtUtc,
            subscription is null ? null : SubscriptionDto.From(subscription, now),
            devices.GetValueOrDefault(tenant.Id),
            branches,
            members);
    }

    private void Audit(string action, Tenant tenant, string? targetEmail, string? detail) =>
        db.Set<PlatformAuditEntry>().Add(PlatformAuditEntry.Create(
            currentUser.RequireUserId(),
            currentUser.Email ?? "unknown",
            action,
            tenant.Id,
            tenant.Name,
            targetEmail,
            detail));

    private static string Describe(TenantSubscription s) =>
        $"{s.PlanCode}/{s.Status}, expires {(s.ExpiresAtUtc is { } e ? e.ToString("yyyy-MM-dd") : "never")}, devices {(s.MaxDevices?.ToString() ?? "unlimited")}, users {(s.MaxUsers?.ToString() ?? "unlimited")}";

    private static string EscapeLike(string value) =>
        value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal).Replace("_", "\\_", StringComparison.Ordinal);

    [LoggerMessage(Level = LogLevel.Information, Message = "Company {TenantId} ({Slug}) created by the platform owner on plan {Plan}")]
    private static partial void LogCompanyCreated(ILogger logger, Guid tenantId, string slug, string plan);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Platform owner reset the password of user {UserId} in company {TenantId}")]
    private static partial void LogPasswordReset(ILogger logger, Guid tenantId, Guid userId);
}
