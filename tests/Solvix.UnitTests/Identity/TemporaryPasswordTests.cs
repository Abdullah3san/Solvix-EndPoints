namespace Solvix.UnitTests.Identity;

using Solvix.Modules.Identity.Application.Platform;
using Solvix.Modules.Identity.Application.Security;
using Solvix.Modules.Identity.Configuration;
using Solvix.Modules.Identity.Domain;

public sealed class TemporaryPasswordTests
{
    [Fact]
    public void Is_easy_to_read_out_and_never_repeats()
    {
        var rules = PasswordRules.From(new IdentitySecurityOptions().Baseline());
        var passwords = Enumerable.Range(0, 500).Select(_ => TemporaryPassword.Generate(rules, "owner@acme.io", "Alex Owner")).ToList();
        Assert.Equal(passwords.Count, passwords.Distinct().Count());
        Assert.All(passwords, p => Assert.Matches("^[A-HJ-NP-Za-km-z2-9]{4}(-[A-HJ-NP-Za-km-z2-9]{4}){3}$", p));
    }

    [Theory]
    [InlineData(10)]
    [InlineData(19)]
    [InlineData(20)]
    [InlineData(64)]
    [InlineData(128)]
    public void Satisfies_the_strictest_company_rules(int minLength)
    {
        var strict = new PasswordRules(minLength, RequireUppercase: true, RequireLowercase: true, RequireDigit: true, RequireSymbol: true, 24, 90);
        for (var i = 0; i < 50; i++)
        {
            Assert.Empty(PasswordPolicy.Validate(TemporaryPassword.Generate(strict, "owner@acme.io", "Alex Owner"), strict, "owner@acme.io", "Alex Owner"));
        }
    }

    [Fact]
    public void Only_the_person_can_end_the_temporary_state()
    {
        var now = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
        var user = User.Create("a@acme.io", "A", "hash", now);
        Assert.False(user.MustChangePassword);
        user.SetTemporaryPassword("temporary", now.AddDays(1));
        Assert.True(user.MustChangePassword);

        // Re-hashing at sign-in (stronger parameters) is not a change of password.
        user.SetPasswordHash("rehashed");
        Assert.True(user.MustChangePassword);
        user.ChangePassword("own", now.AddDays(2));
        Assert.False(user.MustChangePassword);
    }

    [Fact]
    public void Owner_tokens_end_when_the_password_or_the_second_factor_changes()
    {
        var now = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
        var user = User.Create("a@acme.io", "A", "hash", now);
        var original = PlatformCredentialStamp.For(user);
        Assert.Equal(original, PlatformCredentialStamp.For(user));
        user.ChangePassword("own", now.AddSeconds(1));
        var changed = PlatformCredentialStamp.For(user);
        Assert.NotEqual(original, changed);
        Assert.NotEqual(changed, PlatformCredentialStamp.For(now.AddSeconds(1), now.AddSeconds(2)));
    }
}
