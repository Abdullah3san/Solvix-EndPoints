namespace Solvix.Modules.Identity.Application.Platform;

using System.Globalization;
using Solvix.Modules.Identity.Domain;

/// <summary>
/// Identifies the credentials an owner token was issued for. Changing the
/// password or the second factor changes the stamp, which ends every token
/// issued before without keeping a list of them.
/// </summary>
internal static class PlatformCredentialStamp
{
    public static string For(User user) => For(user.PasswordChangedAtUtc, user.MfaEnabledAtUtc);

    public static string For(DateTimeOffset passwordChangedAtUtc, DateTimeOffset? mfaEnabledAtUtc) =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"{passwordChangedAtUtc.ToUnixTimeMilliseconds()}.{mfaEnabledAtUtc?.ToUnixTimeMilliseconds() ?? 0}");
}
