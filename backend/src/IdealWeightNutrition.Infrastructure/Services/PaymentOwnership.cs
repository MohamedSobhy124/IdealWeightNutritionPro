using IdealWeightNutrition.Domain.Checkout;
using IdealWeightNutrition.Domain.Constants;
using IdealWeightNutrition.Domain.Services;
using IdealWeightNutrition.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace IdealWeightNutrition.Infrastructure.Services;

/// <summary>Makes sure one payment at a gateway pays for one thing only.</summary>
internal static class PaymentOwnership
{
    private const decimal Tolerance = 0.02m;

    /// <summary>
    /// True when the Geidea payment found for this order already paid for something else, or may belong
    /// to an older service purchase that used the same number.
    /// </summary>
    public static async Task<bool> GeideaPaymentIsTakenAsync(
        this AppDbContext db, OrderHeader order, string? geideaOrderId, CancellationToken cancellationToken)
    {
        var amount = (decimal)order.OrderTotal;
        return await db.ServicePurchases.AnyAsync(
                p => p.Id == order.Id
                    && p.GatewayReference == null
                    && p.PaymentIntentId == PaymentMethods.Geidea
                    && p.AmountPaid >= amount - Tolerance && p.AmountPaid <= amount + Tolerance,
                cancellationToken)
            || (geideaOrderId is not null
                && (await db.OrderHeaders.AnyAsync(o => o.Id != order.Id && o.GatewayOrderId == geideaOrderId, cancellationToken)
                    || await db.ServicePurchases.AnyAsync(p => p.GatewayOrderId == geideaOrderId, cancellationToken)));
    }

    public static async Task<bool> GeideaPaymentIsTakenAsync(
        this AppDbContext db, ServicePurchase purchase, string? geideaOrderId, CancellationToken cancellationToken)
    {
        var amount = (double)purchase.AmountPaid;
        var tolerance = (double)Tolerance;
        return (purchase.GatewayReference is null
                && await db.OrderHeaders.AnyAsync(
                    o => o.Id == purchase.Id
                        && o.PaymentMethod == PaymentMethods.Geidea
                        && o.OrderTotal >= amount - tolerance && o.OrderTotal <= amount + tolerance,
                    cancellationToken))
            || (geideaOrderId is not null
                && (await db.OrderHeaders.AnyAsync(o => o.GatewayOrderId == geideaOrderId, cancellationToken)
                    || await db.ServicePurchases.AnyAsync(p => p.Id != purchase.Id && p.GatewayOrderId == geideaOrderId, cancellationToken)));
    }
}
