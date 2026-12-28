using IdealWeightNutrition.Domain.Checkout;
using IdealWeightNutrition.Utility;

namespace IdealWeightNutrition.Infrastructure.Services;

/// <summary>Which part of a promo discount belongs to which line, so a return gives back what was paid.</summary>
internal static class PromoShares
{
    /// <summary>Shares the discount out in proportion to the amounts. No share is more than its amount.</summary>
    public static IReadOnlyList<decimal> Split(decimal discount, IReadOnlyList<decimal> amounts) =>
        Share(Math.Clamp(discount, 0, Math.Max(0, amounts.Sum())), amounts);

    /// <summary>
    /// Shares an amount out in proportion to the weights, or evenly when they are all zero. The shares
    /// add up to it exactly.
    /// </summary>
    public static IReadOnlyList<decimal> Share(decimal amount, IReadOnlyList<decimal> weights)
    {
        var total = weights.Sum();
        if (total <= 0)
        {
            weights = weights.Select(_ => 1m).ToList();
            total = weights.Count;
        }

        var shares = new List<decimal>(weights.Count);
        decimal weightSoFar = 0, sharedSoFar = 0;
        foreach (var weight in weights)
        {
            weightSoFar += weight;
            var share = Prices.Round(amount * weightSoFar / total) - sharedSoFar;
            sharedSoFar += share;
            shares.Add(share);
        }

        return shares;
    }

    /// <summary>
    /// The discount on each whole line, by <see cref="OrderDetail.Id"/>. Orders record it at checkout,
    /// because a code can leave some products out. Older orders, and orders whose items staff changed,
    /// share it over all lines.
    /// </summary>
    public static IReadOnlyDictionary<int, decimal> OfLines(OrderHeader order, IEnumerable<OrderDetail> details)
    {
        var lines = details.OrderBy(d => d.Id).ToList();
        var amounts = lines.Select(LineAmount).ToList();
        var discount = Math.Min(Prices.Round(order.DiscountAmount ?? 0), amounts.Sum());

        var recorded = lines.Select(d => d.PromoCodeDiscountAmount ?? 0).ToList();
        var isUsable = recorded.Sum() == discount && recorded.Zip(amounts).All(p => p.First >= 0 && p.First <= p.Second);
        var shares = isUsable ? recorded : Split(discount, amounts);
        return lines.Zip(shares).ToDictionary(p => p.First.Id, p => p.Second);
    }

    /// <summary>What the customer paid for some units of a line.</summary>
    public static decimal PaidFor(OrderDetail line, decimal lineDiscount, int units) =>
        Prices.Round(line.Price * units) - Prices.Round(lineDiscount * units / line.Count);

    private static decimal LineAmount(OrderDetail line) => Prices.Round(line.Price * line.Count);
}
