namespace Solvix.Modules.Identity.Application.Provisioning;

using System.Security.Cryptography;

/// <summary>
/// Generates the one-time passwords an operator hands to a company. Unambiguous
/// characters only (no 0/O, 1/l/I) because the value is read out or pasted by a
/// person; always satisfies the password policy (length, a letter and a digit).
/// </summary>
public static class TemporaryPassword
{
    private const string Letters = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnpqrstuvwxyz";
    private const string Digits = "23456789";
    private const string All = Letters + Digits;
    private const int Groups = 4;
    private const int GroupLength = 4;

    public static string Generate()
    {
        var length = Groups * GroupLength;
        var chars = new char[length];
        for (var i = 0; i < length; i++)
        {
            chars[i] = All[RandomNumberGenerator.GetInt32(All.Length)];
        }

        // Guarantee at least one letter and one digit, at two different positions.
        var letterIndex = RandomNumberGenerator.GetInt32(length);
        var digitIndex = (letterIndex + 1 + RandomNumberGenerator.GetInt32(length - 1)) % length;
        chars[letterIndex] = Letters[RandomNumberGenerator.GetInt32(Letters.Length)];
        chars[digitIndex] = Digits[RandomNumberGenerator.GetInt32(Digits.Length)];

        var groups = Enumerable.Range(0, Groups).Select(g => new string(chars, g * GroupLength, GroupLength));
        return string.Join('-', groups);
    }
}
