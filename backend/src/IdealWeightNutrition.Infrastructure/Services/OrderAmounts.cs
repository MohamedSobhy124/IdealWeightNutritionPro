using IdealWeightNutrition.Domain.Checkout;
using IdealWeightNutrition.Utility;

namespace IdealWeightNutrition.Infrastructure.Services;

/// <summary>The amounts of an order, worked out in one place for the order pages, the invoice and the reports.</summary>
/// <param name="Goods">All lines at their prices, before the promo code.</param>
/// <param name="Discount">What the promo code took off the goods.</param>
internal sealed record OrderAmounts(decimal Goods, decimal Discount, decimal Delivery, decimal Total)
{
    /// <summary>What the customer paid for the goods, with VAT.</summary>
    public decimal Paid => Math.Max(0, Goods - Discount);

    /// <summary>The VAT in the goods. The invoice has always shown delivery without VAT.</summary>
    public decimal Vat => Prices.VatIn(Paid);

    /// <param name="order">With its lines: some old orders did not store the amount of their goods.</param>
    public static OrderAmounts Of(OrderHeader order) => Of(
        order.OrderTotal, order.OrderSubtotal ?? order.Details.Sum(d => d.Price * d.Count), order.DiscountAmount);

    public static OrderAmounts Of(decimal total, decimal goods, decimal? discount) =>
        new(goods, discount ?? 0, Math.Max(0, total - goods + (discount ?? 0)), total);
}
