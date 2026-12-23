namespace Solvix.Modules.Identity.Application.Platform;

using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Solvix.Modules.Identity.Configuration;
using Solvix.Modules.Identity.Domain;
using Solvix.SharedKernel.Persistence;
using Solvix.SharedKernel.Tenancy;

/// <summary>
/// Creates the platform owner account from configuration
/// (<c>Solvix:Platform:OwnerEmail</c> / <c>OwnerPassword</c>). Idempotent: an existing account
/// keeps its password and is only promoted if needed, so restarting the API never resets
/// a password the owner has changed.
/// </summary>
public static class PlatformAdminBootstrapper
{
    public static async Task EnsureAsync(IServiceProvider services, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(services);
        await using var scope = services.CreateAsyncScope();
        var options = scope.ServiceProvider.GetRequiredService<IOptions<PlatformOptions>>().Value;
        var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("Solvix.PlatformBootstrap");
        if (string.IsNullOrWhiteSpace(options.OwnerEmail))
        {
            logger.LogInformation("No platform owner configured (Solvix:Platform:OwnerEmail); the owner dashboard is unavailable until one is.");
            return;
        }

        using var platformScope = scope.ServiceProvider.GetRequiredService<ITenantContextMutator>().BeginPlatformScope();
        var db = scope.ServiceProvider.GetRequiredService<ISolvixDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<User>>();

        var normalized = User.NormalizeEmail(options.OwnerEmail);
        var user = await db.Set<User>().FirstOrDefaultAsync(u => u.NormalizedEmail == normalized, cancellationToken);
        if (user is null)
        {
            if (string.IsNullOrWhiteSpace(options.OwnerPassword))
            {
                throw new InvalidOperationException("Solvix:Platform:OwnerPassword is required to create the platform owner account.");
            }

            user = User.Create(options.OwnerEmail, string.IsNullOrWhiteSpace(options.OwnerDisplayName) ? "Platform owner" : options.OwnerDisplayName, "pending");
            user.SetPasswordHash(hasher.HashPassword(user, options.OwnerPassword));
            user.GrantPlatformAdmin();
            db.Set<User>().Add(user);
            logger.LogWarning("Platform owner account {Email} created from configuration.", options.OwnerEmail);
        }
        else if (!user.IsPlatformAdmin || !user.IsActive)
        {
            user.GrantPlatformAdmin();
            user.Activate();
            logger.LogWarning("Existing account {Email} promoted to platform owner from configuration.", options.OwnerEmail);
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}
