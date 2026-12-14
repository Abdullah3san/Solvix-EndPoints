namespace Solvix.Modules.Tenancy.Application.Platform;

using Solvix.Modules.Tenancy.Domain;
using Solvix.SharedKernel.Identity;
using Solvix.SharedKernel.Tenancy;

/// <summary>The commercial terms of a company, plus what they mean right now.</summary>
public sealed record SubscriptionDto(
    string PlanCode,
    string PlanName,
    SubscriptionStatus Status,
    SubscriptionState State,
    DateTimeOffset StartsAtUtc,
    DateTimeOffset? ExpiresAtUtc,
    int GraceDays,
    int? MaxDevices,
    int? MaxUsers,
    string? Notes,
    int? DaysRemaining)
{
    public static SubscriptionDto From(TenantSubscription s, DateTimeOffset now) => new(
        s.PlanCode,
        SubscriptionPlans.Find(s.PlanCode)?.Name ?? s.PlanCode,
        s.Status,
        s.StateAt(now),
        s.StartsAtUtc,
        s.ExpiresAtUtc,
        s.GraceDays,
        s.MaxDevices,
        s.MaxUsers,
        s.Notes,
        s.ExpiresAtUtc is { } expires ? (int)Math.Floor((expires - now).TotalDays) : null);
}

/// <summary>What a company sees of its own subscription (no internal notes).</summary>
public sealed record TenantSubscriptionDto(
    string PlanCode,
    string PlanName,
    SubscriptionState State,
    DateTimeOffset? ExpiresAtUtc,
    int? DaysRemaining,
    int? MaxDevices,
    int? MaxUsers)
{
    public static TenantSubscriptionDto From(SubscriptionDto s) =>
        new(s.PlanCode, s.PlanName, s.State, s.ExpiresAtUtc, s.DaysRemaining, s.MaxDevices, s.MaxUsers);
}

public sealed record PlanDto(string Code, string Name, int? MaxDevices, int? MaxUsers, int? DefaultDays);

public sealed record PlatformTenantListItem(
    Guid Id,
    string Name,
    string Slug,
    TenantStatus Status,
    DateTimeOffset CreatedAtUtc,
    string? OwnerEmail,
    SubscriptionDto? Subscription,
    int DeviceCount,
    int MemberCount);

public sealed record PlatformMemberDto(
    Guid UserId,
    string Email,
    string DisplayName,
    TenantRole Role,
    bool IsActive,
    bool MustChangePassword,
    DateTimeOffset? LastLoginAtUtc,
    int WorkspaceCount);

public sealed record PlatformTenantDetail(
    Guid Id,
    string Name,
    string Slug,
    TenantStatus Status,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? SuspendedAtUtc,
    SubscriptionDto? Subscription,
    int DeviceCount,
    int BranchCount,
    IReadOnlyList<PlatformMemberDto> Members);

public sealed record PlatformSummaryDto(
    int Companies,
    int Active,
    int OnTrial,
    int InGracePeriod,
    int Expired,
    int Canceled,
    int Suspended,
    int ExpiringWithin14Days,
    int Devices);

/// <summary>Creates a company and its first owner. The platform owner hands over the generated temporary password.</summary>
public sealed record CreateCompanyRequest(
    string CompanyName,
    string? Slug,
    string OwnerEmail,
    string OwnerDisplayName,
    string PlanCode,
    DateTimeOffset? ExpiresAtUtc,
    int? MaxDevices,
    int? MaxUsers,
    string? Notes);

public sealed record CreateCompanyResponse(PlatformTenantDetail Company, string OwnerEmail, string TemporaryPassword);

public sealed record UpdateSubscriptionRequest(
    string PlanCode,
    SubscriptionStatus Status,
    DateTimeOffset? ExpiresAtUtc,
    int GraceDays,
    int? MaxDevices,
    int? MaxUsers,
    string? Notes);

public sealed record ResetPasswordResponse(Guid UserId, string Email, string TemporaryPassword, int WorkspaceCount);

public sealed record AuditEntryDto(
    Guid Id,
    DateTimeOffset AtUtc,
    string ActorEmail,
    string Action,
    Guid? TenantId,
    string? TenantName,
    string? TargetEmail,
    string? Detail);

public sealed record SlugAvailabilityResponse(string Slug, bool IsAvailable);
