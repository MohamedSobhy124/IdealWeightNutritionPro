using IdealWeightNutrition.Contracts.Cart;
using IdealWeightNutrition.Domain.Checkout;

namespace IdealWeightNutrition.Application.Abstractions;

/// <summary>
/// Every stock change an order makes. Whether an order holds stock is recorded on the order, so
/// stock is taken once and given back once, whoever asks and however often.
/// </summary>
/// <remarks>
/// Methods that run inside the caller's transaction send no emails; the caller sends them with
/// <see cref="SendStockAlertsAsync"/> after the commit. Without one, they do it themselves.
/// </remarks>
public interface IInventoryService
{
    /// <summary>Checks a cart before an order is created.</summary>
    /// <param name="ownOrderIds">The customer's own unpaid orders; what they hold counts as available.</param>
    Task EnsureStockAvailableAsync(
        IReadOnlyList<CartItemDto> items,
        IReadOnlyList<int> ownOrderIds,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Takes the stock of a new order, or fails when any of it is gone. The customer's own unpaid
    /// orders for the same goods hand their stock over.
    /// </summary>
    /// <param name="lines">
    /// The lines, before they are saved: an order that already wrote its lines while it waits for
    /// stock can block, and be blocked by, another checkout.
    /// </param>
    Task ReserveStockForOrderAsync(
        int orderId,
        IReadOnlyList<OrderDetail> lines,
        IReadOnlyList<int> ownOrderIds,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Takes the stock of an order that is paid, unless it already holds it. A payment that was made
    /// cannot be refused, so what is missing is recorded on the lines and staff are told.
    /// </summary>
    /// <returns>True when something was missing.</returns>
    Task<bool> DeductStockForOrderAsync(int orderId, CancellationToken cancellationToken = default);

    /// <summary>Gives back the stock an unpaid order was holding. Does nothing when it holds none.</summary>
    Task<bool> ReleaseReservedStockAsync(int orderId, CancellationToken cancellationToken = default);

    Task RestoreStockForReturnAsync(int returnRequestId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gives back every line of an order that is cancelled or refunded. Older orders do not record
    /// whether they hold stock, so for those the caller decides. False when it was already given back.
    /// </summary>
    Task<bool> RestoreStockForOrderAsync(int orderId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Moves stock after an order line's quantity changed: a positive difference takes stock (and
    /// fails when there is not enough), a negative one gives it back.
    /// </summary>
    Task AdjustStockForLineAsync(int orderDetailId, int difference, CancellationToken cancellationToken = default);

    /// <summary>Tells staff about low stock and shortages, and customers about goods that are back.</summary>
    Task SendStockAlertsAsync(CancellationToken cancellationToken = default);
}
