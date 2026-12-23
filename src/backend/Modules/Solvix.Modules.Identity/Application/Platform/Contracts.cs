namespace Solvix.Modules.Identity.Application.Platform;

using FluentValidation;
using Solvix.Modules.Identity.Application.Auth;
using Solvix.Modules.Identity.Application.Security;

/// <summary>Sign-in to the owner console. The codes are only needed when the account uses a second factor.</summary>
public sealed record PlatformLoginRequest(string Email, string Password, string? Code = null, string? RecoveryCode = null);

/// <summary>Either signed in (<see cref="Session"/>), or the password was right and a second-factor code is still needed.</summary>
public sealed record PlatformLoginResponse(bool MfaRequired, PlatformSessionDto? Session);

public sealed record PlatformSessionDto(string AccessToken, DateTimeOffset ExpiresAtUtc, UserDto User);

internal sealed class PlatformLoginRequestValidator : AbstractValidator<PlatformLoginRequest>
{
    public PlatformLoginRequestValidator()
    {
        RuleFor(x => x.Email).NotEmpty().MaximumLength(320);
        RuleFor(x => x.Password).NotEmpty().MaximumLength(PasswordRules.MaxLength);
        RuleFor(x => x.Code).MaximumLength(16);
        RuleFor(x => x.RecoveryCode).MaximumLength(64);
    }
}
