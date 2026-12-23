namespace Solvix.SharedKernel.Web;

/// <summary>Authorization policy names. Registered by the API host.</summary>
public static class Policies
{
    /// <summary>Authenticated user with an active membership in the resolved tenant.</summary>
    public const string TenantMember = "TenantMember";

    /// <summary>Tenant Owner or Admin.</summary>
    public const string TenantAdmin = "TenantAdmin";

    /// <summary>Tenant Owner only.</summary>
    public const string TenantOwner = "TenantOwner";

    /// <summary>
    /// The platform owner (operator of this installation). Carries no tenant: the policy is
    /// satisfied only by tokens issued by the platform login, never by tenant tokens.
    /// </summary>
    public const string PlatformAdmin = "PlatformAdmin";

    /// <summary>
    /// An enrolled device authenticated by its client certificate (mutual TLS).
    /// User tokens never satisfy this policy and device certificates never
    /// satisfy the user policies.
    /// </summary>
    public const string Device = "Device";
}
