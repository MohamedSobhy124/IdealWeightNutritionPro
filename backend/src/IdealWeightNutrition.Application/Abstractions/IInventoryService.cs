using IdealWeightNutrition.Contracts.Cart;

namespace IdealWeightNutrition.Application.Abstractions;

public interface IInventoryService
{
    Task EnsureStockAvailableAsync(IReadOnlyList<CartItemDto> items, CancellationToken cancellationToken = default);

    Task DeductStockForOrderAsync(int orderId, CancellationToken cancellationToken = default);

    Task RestoreStockForReturnAsync(int returnRequestId, CancellationToken cancellationToken = default);

    /// <summary>Restores stock for every line of an order that is being cancelled.</summary>
    Task RestoreStockForOrderAsync(int orderId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Moves stock after an order line's quantity changed: a positive difference takes stock (and
    /// fails when there is not enough), a negative one gives it back.
    /// </summary>
    Task AdjustStockForLineAsync(int orderDetailId, int difference, CancellationToken cancellationToken = default);
}
