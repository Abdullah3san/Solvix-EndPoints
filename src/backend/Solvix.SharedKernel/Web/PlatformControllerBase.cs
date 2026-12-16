namespace Solvix.SharedKernel.Web;

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

/// <summary>
/// Base for the platform owner's API (<c>/api/v{version}/platform/...</c>). Unlike
/// <see cref="ApiControllerBase"/> it does NOT require a tenant: the caller is the operator
/// of the installation and may look across tenants. Only tokens issued by the platform login
/// satisfy <see cref="Policies.PlatformAdmin"/>.
/// </summary>
[ApiController]
[Authorize(Policy = Policies.PlatformAdmin)]
[Produces("application/json")]
public abstract class PlatformControllerBase : ControllerBase
{
}
