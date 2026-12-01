using IdealWeightNutrition.Contracts.Orders;

namespace IdealWeightNutrition.Application.Abstractions;

public interface IOrderService
{
    Task<IReadOnlyList<OrderSummaryDto>> ListUserOrdersAsync(string userId, CancellationToken cancellationToken = default);

    /// <summary>Order for its owner (signed-in user) or for a guest holding the order's secure access token.</summary>
    Task<OrderDto?> GetOrderAsync(int orderId, string? userId, string? accessToken, CancellationToken cancellationToken = default);

    /// <summary>
    /// Re-sends the order confirmation email (with the secure link) when the order id and email match.
    /// Does nothing on a mismatch so callers cannot tell which orders exist.
    /// </summary>
    Task ResendOrderLinkAsync(TrackOrderRequest request, CancellationToken cancellationToken = default);
}
