namespace Solvix.Modules.Identity.Configuration;

using System.ComponentModel.DataAnnotations;

/// <summary>
/// The platform owner (<c>Solvix:Platform</c>): the one account that can create
/// companies. Companies cannot sign up by themselves, so without it no company
/// can be added.
/// </summary>
public sealed class PlatformOptions
{
    public const string SectionName = "Solvix:Platform";

    /// <summary>Sign-in address of the owner. Empty: nobody can open the owner console.</summary>
    public string OwnerEmail { get; set; } = string.Empty;

    /// <summary>
    /// Used once, to create the account. Restarting never overwrites a password the
    /// owner has changed since, so this can be removed after the first start.
    /// </summary>
    public string OwnerPassword { get; set; } = string.Empty;

    public string OwnerDisplayName { get; set; } = "Platform owner";

    /// <summary>How long the owner stays signed in. There is no refresh: afterwards the password is asked again.</summary>
    [Range(5, 480)]
    public int SessionMinutes { get; set; } = 60;
}
