namespace Solvix.Modules.Identity.Application.Platform;

using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Solvix.Modules.Identity.Application.Auth;
using Solvix.Modules.Identity.Domain;
using Solvix.SharedKernel.Abstractions;
using Solvix.SharedKernel.Exceptions;
using Solvix.SharedKernel.Persistence;
using Solvix.SharedKernel.Tenancy;

public interface IPlatformAuthService
{
    Task<PlatformAuthResponse> LoginAsync(LoginRequest request, CancellationToken cancellationToken);

    Task<UserDto> GetCurrentAsync(Guid userId, CancellationToken cancellationToken);

    Task<PlatformAuthResponse> ChangePasswordAsync(Guid userId, ChangePasswordRequest request, CancellationToken cancellationToken);
}

/// <summary>
/// Sign-in of the platform owner. Deliberately a separate door from the tenant login:
/// it issues a token without a tenant, which no tenant policy accepts, and it refuses
/// every account that is not flagged as platform admin with the same generic error a
/// wrong password gets.
/// </summary>
internal sealed partial class PlatformAuthService(
    ISolvixDbContext db,
    IPasswordHasher<User> passwordHasher,
    ITokenService tokenService,
    ITenantContextMutator tenantContextMutator,
    IClock clock,
    ILogger<PlatformAuthService> logger) : IPlatformAuthService
{
    public async Task<PlatformAuthResponse> LoginAsync(LoginRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        using var platformScope = tenantContextMutator.BeginPlatformScope();

        var normalized = User.NormalizeEmail(request.Email);
        var user = await db.Set<User>().FirstOrDefaultAsync(u => u.NormalizedEmail == normalized, cancellationToken);

        if (user is not { IsActive: true, IsPlatformAdmin: true }
            || passwordHasher.VerifyHashedPassword(user, user.PasswordHash, request.Password) == PasswordVerificationResult.Failed)
        {
            LogFailedLogin(logger, normalized);
            throw new UnauthorizedException("Invalid e-mail or password.");
        }

        user.RecordLogin(clock.UtcNow);
        await db.SaveChangesAsync(cancellationToken);
        return Build(user);
    }

    public async Task<UserDto> GetCurrentAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await RequireAdminAsync(userId, cancellationToken);
        return new UserDto(user.Id, user.Email, user.DisplayName);
    }

    public async Task<PlatformAuthResponse> ChangePasswordAsync(Guid userId, ChangePasswordRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var user = await RequireAdminAsync(userId, cancellationToken);
        if (passwordHasher.VerifyHashedPassword(user, user.PasswordHash, request.CurrentPassword) == PasswordVerificationResult.Failed)
        {
            throw new ValidationException("currentPassword", "The current password is incorrect.");
        }

        if (request.CurrentPassword == request.NewPassword)
        {
            throw new ValidationException("newPassword", "The new password must be different from the current one.");
        }

        user.ChangePasswordHash(passwordHasher.HashPassword(user, request.NewPassword));
        await db.SaveChangesAsync(cancellationToken);
        return Build(user);
    }

    private async Task<User> RequireAdminAsync(Guid userId, CancellationToken cancellationToken)
    {
        using var platformScope = tenantContextMutator.BeginPlatformScope();
        var user = await db.Set<User>().FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
        return user is { IsActive: true, IsPlatformAdmin: true } ? user : throw new UnauthorizedException();
    }

    private PlatformAuthResponse Build(User user)
    {
        var token = tokenService.IssuePlatform(user);
        return new PlatformAuthResponse(token.AccessToken, token.ExpiresAtUtc, new UserDto(user.Id, user.Email, user.DisplayName));
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Failed platform login attempt for {NormalizedEmail}")]
    private static partial void LogFailedLogin(ILogger logger, string normalizedEmail);
}
