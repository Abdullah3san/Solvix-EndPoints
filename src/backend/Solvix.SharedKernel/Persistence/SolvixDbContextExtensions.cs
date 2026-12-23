namespace Solvix.SharedKernel.Persistence;

using Microsoft.EntityFrameworkCore;

public static class SolvixDbContextExtensions
{
    /// <summary>Runs <paramref name="work"/> in one database transaction, compatible with the retrying execution strategy.</summary>
    public static async Task<T> InTransactionAsync<T>(this ISolvixDbContext db, Func<CancellationToken, Task<T>> work, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(work);
        var strategy = db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(
            async ct =>
            {
                await using var transaction = await db.Database.BeginTransactionAsync(ct);
                var result = await work(ct);
                await transaction.CommitAsync(ct);
                return result;
            },
            cancellationToken);
    }
}
