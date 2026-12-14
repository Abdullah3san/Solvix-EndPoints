namespace Solvix.Modules.Identity.Application.Auth;

using Solvix.SharedKernel.Identity;

public sealed record LoginRequest(string Email, string Password, string? TenantSlug);

public sealed record SwitchTenantRequest(string TenantSlug);

public sealed record AuthResponse(
    string AccessToken,
    DateTimeOffset ExpiresAtUtc,
    UserDto User,
    AuthTenantDto Tenant,
    IReadOnlyList<AuthTenantDto> AvailableTenants)
{
    /// <summary>True when the user signed in with a temporary password and must set a new one first.</summary>
    public bool MustChangePassword { get; init; }
}

public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword);

public sealed record UserDto(Guid Id, string Email, string DisplayName);

public sealed record AuthTenantDto(Guid Id, string Slug, string Name, TenantRole Role);

public sealed record CurrentUserDto(UserDto User, AuthTenantDto Tenant)
{
    public bool MustChangePassword { get; init; }
}

/// <summary>Response of the platform-owner login.</summary>
public sealed record PlatformAuthResponse(string AccessToken, DateTimeOffset ExpiresAtUtc, UserDto User);
