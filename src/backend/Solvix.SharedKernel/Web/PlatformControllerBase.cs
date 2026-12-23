namespace Solvix.SharedKernel.Web;

using Microsoft.AspNetCore.Mvc;

/// <summary>
/// Base for the platform owner's API (<c>/api/v{version}/platform/...</c>): the
/// company that sells Solvix, not one of its customers. These controllers have
/// no tenant. Each action still has to declare its access, normally with
/// <see cref="Authorization.PlatformAdminAttribute"/>; the host refuses to start otherwise.
/// </summary>
[ApiController]
[Produces("application/json")]
public abstract class PlatformControllerBase : ControllerBase
{
}
