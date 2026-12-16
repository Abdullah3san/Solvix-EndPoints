namespace Solvix.Modules.Identity.Api;

using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Solvix.Modules.Identity.Application.Auth;
using Solvix.Modules.Identity.Application.Platform;
using Solvix.SharedKernel.Identity;
using Solvix.SharedKernel.Web;

/// <summary>Sign-in and account of the platform owner (not tied to any company).</summary>
[ApiVersion(1.0)]
[Route("api/v{version:apiVersion}/platform/auth")]
public sealed class PlatformAuthController(IPlatformAuthService auth, ICurrentUser currentUser) : PlatformControllerBase
{
    [HttpPost("login")]
    [AllowAnonymous]
    [ProducesResponseType<PlatformAuthResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PlatformAuthResponse>> Login([FromBody] LoginRequest request, CancellationToken cancellationToken) =>
        Ok(await auth.LoginAsync(request, cancellationToken));

    [HttpGet("me")]
    [ProducesResponseType<UserDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<UserDto>> Me(CancellationToken cancellationToken) =>
        Ok(await auth.GetCurrentAsync(currentUser.RequireUserId(), cancellationToken));

    [HttpPost("change-password")]
    [ProducesResponseType<PlatformAuthResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PlatformAuthResponse>> ChangePassword([FromBody] ChangePasswordRequest request, CancellationToken cancellationToken) =>
        Ok(await auth.ChangePasswordAsync(currentUser.RequireUserId(), request, cancellationToken));
}
