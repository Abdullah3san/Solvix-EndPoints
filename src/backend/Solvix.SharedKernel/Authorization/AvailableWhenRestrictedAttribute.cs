namespace Solvix.SharedKernel.Authorization;

/// <summary>Why a signed-in member is limited to a few endpoints for now.</summary>
[Flags]
public enum AccessRestrictions
{
    None = 0,

    /// <summary>The member signed in with a temporary password and has not replaced it yet.</summary>
    PasswordChangeRequired = 1,

    /// <summary>The company's subscription ended, was cancelled or is suspended.</summary>
    SubscriptionInactive = 2,
}

/// <summary>
/// Keeps an endpoint reachable while the caller is under the given
/// <see cref="AccessRestrictions"/>. Everything without this attribute is refused
/// in that state, so a new endpoint is blocked by default instead of leaking
/// access to a company that no longer has a subscription.
/// </summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
public sealed class AvailableWhenRestrictedAttribute(AccessRestrictions restrictions) : Attribute
{
    public AccessRestrictions Restrictions { get; } = restrictions;
}
