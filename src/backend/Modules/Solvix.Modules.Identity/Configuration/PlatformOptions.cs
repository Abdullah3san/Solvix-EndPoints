namespace Solvix.Modules.Identity.Configuration;

/// <summary>
/// Bootstrap of the platform owner (the operator of this installation).
/// Bound from <c>Solvix:Platform</c>; the password is only used when the account does not exist yet.
/// </summary>
public sealed class PlatformOptions
{
    public const string SectionName = "Solvix:Platform";

    public string? OwnerEmail { get; set; }

    public string? OwnerPassword { get; set; }

    public string? OwnerDisplayName { get; set; }
}
