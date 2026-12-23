namespace Solvix.Modules.Identity.Api;

using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Solvix.Modules.Identity.Application.Account;
using Solvix.Modules.Identity.Application.Auth;
using Solvix.Modules.Identity.Application.Platform;
using Solvix.SharedKernel.Authorization;
using Solvix.SharedKernel.Web;

/// <summary>Sign-in and password of the platform owner. Separate from the company sign-in on purpose.</summary>
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/platform/auth")]
public sealed class PlatformAuthController(IPlatformAuthService auth) : PlatformControllerBase
{
    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Credentials)]
    [ProducesResponseType<PlatformLoginResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<PlatformLoginResponse>> Login([FromBody] PlatformLoginRequest request, CancellationToken cancellationToken) =>
        Ok(await auth.LoginAsync(request, cancellationToken));

    [HttpGet("me")]
    [PlatformAdmin]
    [ProducesResponseType<UserDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<UserDto>> Me(CancellationToken cancellationToken) =>
        Ok(await auth.GetCurrentAsync(cancellationToken));

    [HttpPost("change-password")]
    [PlatformAdmin]
    [EnableRateLimiting(RateLimitPolicies.Credentials)]
    [ProducesResponseType<PlatformSessionDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PlatformSessionDto>> ChangePassword([FromBody] ChangePasswordRequest request, CancellationToken cancellationToken) =>
        Ok(await auth.ChangePasswordAsync(request, cancellationToken));
}
