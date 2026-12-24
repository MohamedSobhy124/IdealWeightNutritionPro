using IdealWeightNutrition.Domain.Checkout;

namespace IdealWeightNutrition.Infrastructure.Services;

/// <summary>Which part of a promo discount belongs to which line, so a return gives back what was paid.</summary>
internal static class PromoShares
{
    /// <summary>Shares the discount out in proportion to the amounts. The shares add up to it exactly.</summary>
    public static IReadOnlyList<decimal> Split(decimal discount, IReadOnlyList<decimal> amounts)
    {
        var total = amounts.Sum();
        if (total <= 0 || discount <= 0)
            return amounts.Select(_ => 0m).ToList();

        discount = Math.Min(discount, total);
        var shares = new List<decimal>(amounts.Count);
        decimal amountSoFar = 0, sharedSoFar = 0;
        foreach (var amount in amounts)
        {
            amountSoFar += amount;
            var share = Round(discount * amountSoFar / total) - sharedSoFar;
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
        var discount = Math.Min(Round((decimal)(order.DiscountAmount ?? 0)), amounts.Sum());

        var recorded = lines.Select(d => d.PromoCodeDiscountAmount ?? 0).ToList();
        var isUsable = recorded.Sum() == discount && recorded.Zip(amounts).All(p => p.First >= 0 && p.First <= p.Second);
        var shares = isUsable ? recorded : Split(discount, amounts);
        return lines.Zip(shares).ToDictionary(p => p.First.Id, p => p.Second);
    }

    /// <summary>What the customer paid for some units of a line.</summary>
    public static decimal PaidFor(OrderDetail line, decimal lineDiscount, int units) =>
        Round((decimal)line.Price * units) - Round(lineDiscount * units / line.Count);

    private static decimal LineAmount(OrderDetail line) => Round((decimal)line.Price * line.Count);

    private static decimal Round(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);
}
