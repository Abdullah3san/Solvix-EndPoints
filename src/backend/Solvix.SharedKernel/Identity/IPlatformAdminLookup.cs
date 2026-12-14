namespace Solvix.SharedKernel.Identity;

/// <summary>Confirms that the holder of a platform token is still an active platform owner. Implemented by Identity.</summary>
public interface IPlatformAdminLookup
{
    Task<bool> IsActiveAsync(Guid userId, CancellationToken cancellationToken);
}
