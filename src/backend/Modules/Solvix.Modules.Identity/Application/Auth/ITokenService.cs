namespace Solvix.Modules.Identity.Application.Auth;

using Solvix.Modules.Identity.Domain;
using Solvix.SharedKernel.Tenancy;

public interface ITokenService
{
    /// <summary>Issues a short-lived access token bound to <paramref name="session"/>.</summary>
    IssuedToken Issue(User user, TenantDescriptor tenant, UserSession session);

    /// <summary>
    /// Issues a token for the owner console: no tenant, no session, and a stamp of the
    /// credentials it was issued for so that changing them ends it.
    /// </summary>
    IssuedToken IssuePlatform(User user, TimeSpan lifetime);
}

public sealed record IssuedToken(string AccessToken, DateTimeOffset ExpiresAtUtc);
