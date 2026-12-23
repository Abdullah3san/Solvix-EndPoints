namespace Solvix.Modules.Identity.Application.Platform;

using Solvix.Modules.Identity.Application.Audit;
using Solvix.Modules.Identity.Domain;
using Solvix.SharedKernel.Identity;
using Solvix.SharedKernel.Platform;

/// <summary>
/// Writes the owner's actions to the same append-only trail as sign-ins, filed
/// under the company they affect. The acting account is the signed-in owner; it
/// is empty for calls made with the operator key, which names no person.
/// </summary>
internal sealed class PlatformAuditLog(IAuthAuditLog audit, ICurrentUser currentUser) : IPlatformAuditLog
{
    public void Record(string action, Guid tenantId, Guid? targetUserId = null, string? targetEmail = null, string? detail = null) =>
        audit.Record(action, AuditOutcome.Success, tenantId, targetUserId, targetEmail, detail: detail, actorUserId: currentUser.UserId);
}
