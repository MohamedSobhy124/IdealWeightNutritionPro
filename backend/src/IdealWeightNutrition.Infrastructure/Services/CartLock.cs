using IdealWeightNutrition.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace IdealWeightNutrition.Infrastructure.Services;

internal static class CartLock
{
    /// <summary>
    /// Other additions to this customer's cart wait until the returned transaction ends. Without it, two
    /// at the same moment both find no line for the product and both start one. It locks a name, not rows,
    /// so placing an order never waits for it.
    /// </summary>
    public static async Task<IDbContextTransaction> LockCartAsync(this AppDbContext db, string userId, CancellationToken cancellationToken)
    {
        var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var name = $"cart:{userId}";
            await db.Database.ExecuteSqlAsync(
                $"""
                DECLARE @result int;
                EXEC @result = sp_getapplock @Resource = {name}, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 15000;
                IF @result < 0 THROW 51000, 'The cart is still being changed by another request.', 1;
                """,
                cancellationToken);
            return transaction;
        }
        catch
        {
            await transaction.DisposeAsync();
            throw;
        }
    }
}
