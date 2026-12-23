namespace Solvix.Modules.Tenancy.Application.Platform;

using Solvix.Modules.Billing.Application;
using Solvix.Modules.Billing.Domain;
using Solvix.Modules.Identity.Domain;
using Solvix.SharedKernel.Tenancy;

/// <summary>Counts for the top of the owner console. Subscription states are the ones that apply right now.</summary>
/// <param name="EndingSoon">Trials and paid periods that end within the next 14 days.</param>
/// <param name="Suspended">Companies the owner has suspended, whatever their subscription says.</param>
public sealed record PlatformSummaryDto(
    int Companies,
    int Active,
    int OnTrial,
    int PastDue,
    int Ended,
    int Suspended,
    int EndingSoon,
    int Devices);

public sealed record PlatformCompanyListItem(
    Guid Id,
    string Name,
    string Slug,
    TenantStatus Status,
    DateTimeOffset CreatedAtUtc,
    string? OwnerEmail,
    SubscriptionDto? Subscription,
    int DeviceCount,
    int MemberCount);

/// <param name="CompanyCount">In how many companies the person is active: resetting the password affects all of them.</param>
public sealed record PlatformMemberDto(
    Guid UserId,
    string Email,
    string DisplayName,
    IReadOnlyList<string> Roles,
    bool IsActive,
    bool MustChangePassword,
    bool MfaEnabled,
    bool IsPlatformAdmin,
    DateTimeOffset? LastLoginAtUtc,
    int CompanyCount);

public sealed record PlatformCompanyDto(
    Guid Id,
    string Name,
    string Slug,
    TenantStatus Status,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? SuspendedAtUtc,
    SubscriptionDto? Subscription,
    int DeviceCount,
    IReadOnlyList<PlatformMemberDto> Members);

/// <summary>A new customer: the company, its first administrator and the terms agreed with it.</summary>
public sealed record CreateCompanyRequest(
    string CompanyName,
    string? Slug,
    string OwnerEmail,
    string OwnerDisplayName,
    SubscriptionTerms Subscription);

/// <param name="TemporaryPassword">Shown once. It is not stored, so a lost one has to be reset.</param>
public sealed record CreateCompanyResponse(PlatformCompanyDto Company, string OwnerEmail, string TemporaryPassword);

/// <param name="TemporaryPassword">Shown once. It is not stored, so a lost one has to be reset again.</param>
public sealed record ResetPasswordResponse(Guid UserId, string Email, string TemporaryPassword, int CompanyCount);

public sealed record SlugAvailabilityResponse(string Slug, bool IsAvailable);

/// <param name="ActorEmail">The owner who acted; null for actions made with the operator key.</param>
/// <param name="TargetEmail">The account the action was about, if any.</param>
public sealed record PlatformAuditEntryDto(
    Guid Id,
    DateTimeOffset OccurredAtUtc,
    string Action,
    AuditOutcome Outcome,
    string? ActorEmail,
    Guid? TenantId,
    string? CompanyName,
    string? TargetEmail,
    string? IpAddress,
    string? Detail);
