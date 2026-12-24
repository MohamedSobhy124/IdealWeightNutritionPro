using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Domain.Checkout;
using Microsoft.Extensions.Logging;

namespace IdealWeightNutrition.Infrastructure.Services;

/// <summary>Gives stock and promo uses back when an order is cancelled or fully refunded.</summary>
internal sealed class OrderReversal
{
    private readonly IInventoryService _inventory;
    private readonly IPromoCodeService _promoCodes;
    private readonly OrderAuditTrail _audit;
    private readonly ILogger<OrderReversal> _logger;

    public OrderReversal(
        IInventoryService inventory,
        IPromoCodeService promoCodes,
        OrderAuditTrail audit,
        ILogger<OrderReversal> logger)
    {
        _inventory = inventory;
        _promoCodes = promoCodes;
        _audit = audit;
        _logger = logger;
    }

    public async Task ReleasePromoUsageAsync(OrderHeader order, CancellationToken cancellationToken)
    {
        try
        {
            var released = await _promoCodes.ReleaseUsageAsync(PromoUse.ForOrder(order.Id), cancellationToken);
            if (released > 0)
            {
                await _audit.LogAsync(
                    order.Id,
                    "Promo Usage Released",
                    actionDetails: "The promo code use was given back because the order was cancelled or refunded.",
                    cancellationToken: cancellationToken);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to release promo usage for order #{OrderId}", order.Id);
        }
    }

    public async Task RestoreStockAsync(OrderHeader order, CancellationToken cancellationToken)
    {
        try
        {
            if (!await _inventory.RestoreStockForOrderAsync(order.Id, cancellationToken))
                return;

            await _audit.LogAsync(
                order.Id,
                "Restore Stock",
                "Stock returned to inventory after the order was cancelled or refunded.",
                cancellationToken: cancellationToken);
        }
        catch (Exception ex)
        {
            // The cancel or refund itself already succeeded; surface the problem in the logs.
            _logger.LogError(ex, "Failed to restore stock for order #{OrderId}", order.Id);
        }
    }
}
