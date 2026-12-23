namespace Solvix.Modules.Identity.Application.Security;

using System.Security.Cryptography;

/// <summary>
/// Generates the passwords the platform owner hands over by phone or message.
/// Groups of four without look-alike characters (0/O, 1/l/I), so they can be read
/// out; about 90 bits of randomness at the default length. They always satisfy the
/// given rules, whatever a company demands.
/// </summary>
internal static class TemporaryPassword
{
    private const string Upper = "ABCDEFGHJKLMNPQRSTUVWXYZ";
    private const string Lower = "abcdefghijkmnpqrstuvwxyz";
    private const string Digits = "23456789";
    private const string All = Upper + Lower + Digits;
    private const int GroupLength = 4;
    private const int MinGroups = 4;

    public static string Generate(PasswordRules rules, string? email, string? displayName)
    {
        ArgumentNullException.ThrowIfNull(rules);

        // Each group adds four characters and a hyphen (which also counts as the symbol).
        var groups = Math.Max(MinGroups, (int)Math.Ceiling((rules.MinLength + 1) / (GroupLength + 1.0)));
        string candidate;
        do
        {
            var characters = RandomNumberGenerator.GetItems<char>(All, groups * GroupLength);
            candidate = string.Join('-', characters.Chunk(GroupLength).Select(g => new string(g)));
        }
        while (!candidate.Any(char.IsUpper)
            || !candidate.Any(char.IsLower)
            || !candidate.Any(char.IsDigit)
            || PasswordPolicy.Validate(candidate, rules, email, displayName).Count > 0);

        return candidate;
    }
}
