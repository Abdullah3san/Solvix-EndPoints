namespace Solvix.Modules.Identity.Application.Platform;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Solvix.Modules.Identity.Application.Security;
using Solvix.Modules.Identity.Configuration;
using Solvix.Modules.Identity.Domain;
using Solvix.SharedKernel.Abstractions;
using Solvix.SharedKernel.Exceptions;
using Solvix.SharedKernel.Persistence;
using Solvix.SharedKernel.Tenancy;

/// <summary>
/// Creates the platform owner account from configuration at start-up. Safe to
/// repeat: an account that already exists keeps its password and is only
/// promoted, so a restart never resets what the owner has chosen since.
/// </summary>
public static partial class PlatformOwnerBootstrapper
{
    public static async Task EnsureAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        await using var scope = services.CreateAsyncScope();
        var provider = scope.ServiceProvider;
        var options = provider.GetRequiredService<IOptions<PlatformOptions>>().Value;
        var logger = provider.GetRequiredService<ILoggerFactory>().CreateLogger("Solvix.PlatformOwner");
        var email = options.OwnerEmail.Trim();
        if (email.Length == 0)
        {
            LogNotConfigured(logger);
            return;
        }

        using var platformScope = provider.GetRequiredService<ITenantContextMutator>().BeginPlatformScope();
        var db = provider.GetRequiredService<ISolvixDbContext>();
        var now = provider.GetRequiredService<IClock>().UtcNow;
        var normalized = User.NormalizeEmail(email);
        var user = await db.Set<User>().FirstOrDefaultAsync(u => u.NormalizedEmail == normalized, cancellationToken);
        if (user is null)
        {
            var displayName = string.IsNullOrWhiteSpace(options.OwnerDisplayName) ? "Platform owner" : options.OwnerDisplayName.Trim();
            var passwords = provider.GetRequiredService<IPasswordService>();
            var rules = PasswordRules.From(provider.GetRequiredService<IOptions<IdentitySecurityOptions>>().Value.Baseline());
            var problems = PasswordPolicy.Validate(options.OwnerPassword, rules, email, displayName);
            if (problems.Count > 0)
            {
                // Refusing to start beats running without an owner, or with a guessable one.
                throw new InvalidOperationException($"Solvix:Platform:OwnerPassword cannot be used for the owner account: {string.Join(" ", problems)}");
            }

            user = User.Create(email, displayName, "pending", now);
            user.SetPasswordHash(passwords.Hash(user, options.OwnerPassword));
            user.MarkEmailVerified(now);
            db.Set<User>().Add(user);
        }
        else if (user is { IsPlatformAdmin: true, IsActive: true })
        {
            return;
        }

        user.GrantPlatformAdmin();
        user.Activate();
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            LogGranted(logger, user.Id);
        }
        catch (DbUpdateException) when (!cancellationToken.IsCancellationRequested)
        {
            // Two API instances starting together: the other one created the account. Anything else is a real failure.
            if (!await db.Set<User>().AnyAsync(u => u.NormalizedEmail == normalized && u.IsPlatformAdmin, cancellationToken))
            {
                throw;
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "No platform owner is configured (Solvix:Platform:OwnerEmail). Nobody can open the owner console, so no company can be added.")]
    private static partial void LogNotConfigured(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Account {UserId} is now the platform owner, as configured in Solvix:Platform.")]
    private static partial void LogGranted(ILogger logger, Guid userId);
}
