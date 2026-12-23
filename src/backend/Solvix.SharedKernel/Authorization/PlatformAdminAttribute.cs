namespace Solvix.SharedKernel.Authorization;

using Microsoft.AspNetCore.Authorization;

/// <summary>
/// Reserved for the platform owner: a token issued by the owner console sign-in.
/// Tenant tokens and device certificates never satisfy it, and an owner token is
/// accepted nowhere else. Counts as the endpoint's access declaration.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
public sealed class PlatformAdminAttribute : AuthorizeAttribute
{
    public PlatformAdminAttribute()
    {
        Policy = Web.Policies.PlatformAdmin;
    }
}
