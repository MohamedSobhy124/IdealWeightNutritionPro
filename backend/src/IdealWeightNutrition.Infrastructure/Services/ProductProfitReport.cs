using IdealWeightNutrition.Domain.Catalogue;
using IdealWeightNutrition.Domain.Checkout;
using IdealWeightNutrition.Domain.Constants;
using IdealWeightNutrition.Domain.Returns;
using IdealWeightNutrition.Infrastructure.Persistence;
using IdealWeightNutrition.Utility;
using Microsoft.EntityFrameworkCore;

namespace IdealWeightNutrition.Infrastructure.Services;

/// <summary>
/// What each product earned: the money customers paid for it, after promo codes and refunds, minus what
/// it cost the store. The price of a combo is shared over the products in it, as the combo is set up now.
/// </summary>
internal static class ProductProfitReport
{
    private const string Header =
        "Product ID,Product Title (EN),Product Title (AR),Store Cost,Total Quantity Sold,Total Revenue,Total Cost,Total Profit,Average Selling Price,Profit Per Unit,Profit %,Number of Orders,Promo Discount,Refunded";

    private static readonly string[] EarningStatuses =
    [
        PaymentStatuses.Paid,
        PaymentStatuses.DelayedPayment,
        PaymentStatuses.Authorized,
        PaymentStatuses.PartiallyRefunded
    ];

    /// <summary>One product of an order line, with the units in one unit of that line.</summary>
    private readonly record struct Part(int ProductId, int Units, decimal Price);

    private sealed class Earned
    {
        public int Units { get; set; }
        public decimal Goods { get; set; }
        public decimal Discount { get; set; }
        public decimal Refunded { get; set; }
        public HashSet<int> Orders { get; } = [];
        public decimal Revenue => Goods - Discount - Refunded;
    }

    /// <param name="dateFrom">First and last day on which the order was placed.</param>
    public static async Task<byte[]> BuildAsync(
        AppDbContext db, DateTime? dateFrom, DateTime? dateTo, CancellationToken cancellationToken)
    {
        // A cancelled order that is paid waits for its refund: nothing was sold.
        var query = db.OrderHeaders.AsNoTracking()
            .Where(o => EarningStatuses.Contains(o.PaymentStatus!) && o.OrderStatus != OrderStatuses.Cancelled);
        if (dateFrom is { } from)
            query = query.Where(o => o.OrderDate >= from.Date);
        if (dateTo is { } to)
            query = query.Where(o => o.OrderDate < to.Date.AddDays(1));

        var orders = await query
            .Select(o => new OrderHeader { Id = o.Id, DiscountAmount = o.DiscountAmount, Details = o.Details.ToList() })
            .ToListAsync(cancellationToken);
        var refunds = (await LoadRefundsAsync(db, query, cancellationToken)).ToLookup(r => r.OrderHeaderId);
        var parts = await LoadPartsAsync(db, orders.SelectMany(o => o.Details).ToList(), cancellationToken);

        var earned = new Dictionary<int, Earned>();
        foreach (var order in orders)
            Add(earned, order, refunds[order.Id].ToList(), parts);

        return await WriteAsync(db, earned, orders.Count, cancellationToken);
    }

    private sealed record Refund(int OrderHeaderId, int? ReturnRequestId, decimal Amount, List<ReturnRequestItem> Returned);

    private static Task<List<Refund>> LoadRefundsAsync(
        AppDbContext db, IQueryable<OrderHeader> orders, CancellationToken cancellationToken) =>
        db.OrderRefunds.AsNoTracking()
            .Where(r => r.Status == OrderRefundStatuses.Succeeded && orders.Any(o => o.Id == r.OrderHeaderId))
            .OrderBy(r => r.Id)
            .Select(r => new Refund(
                r.OrderHeaderId,
                r.ReturnRequestId,
                r.Amount,
                db.ReturnRequestItems.Where(i => i.ReturnRequestId == r.ReturnRequestId).ToList()))
            .ToListAsync(cancellationToken);

    /// <returns>The products behind each order line, by <see cref="OrderDetail.Id"/>.</returns>
    private static async Task<IReadOnlyDictionary<int, IReadOnlyList<Part>>> LoadPartsAsync(
        AppDbContext db, IReadOnlyCollection<OrderDetail> lines, CancellationToken cancellationToken)
    {
        var comboIds = lines.Where(d => d.ComboOfferId is > 0).Select(d => d.ComboOfferId!.Value).Distinct().ToList();
        var combos = comboIds.Count == 0
            ? []
            : (await db.ComboOfferItems.AsNoTracking()
                .Where(i => comboIds.Contains(i.ComboOfferId) && !i.IsDeleted && i.Quantity > 0)
                .Select(i => new
                {
                    i.ComboOfferId,
                    Part = new Part(
                        i.ProductId,
                        i.Quantity,
                        db.Set<ProductVariant>().Where(v => v.Id == i.ProductVariantId).Select(v => (decimal?)v.Price).FirstOrDefault()
                            ?? db.Products.Where(p => p.Id == i.ProductId).Select(p => p.Price).FirstOrDefault())
                })
                .ToListAsync(cancellationToken))
                .GroupBy(i => i.ComboOfferId, i => i.Part)
                .ToDictionary(g => g.Key, g => (IReadOnlyList<Part>)g.ToList());

        return lines.ToDictionary(
            d => d.Id,
            d => combos.GetValueOrDefault(d.ComboOfferId ?? 0) ?? [new Part(d.ProductId, 1, d.Price)]);
    }

    private static void Add(
        Dictionary<int, Earned> earned,
        OrderHeader order,
        IReadOnlyCollection<Refund> refunds,
        IReadOnlyDictionary<int, IReadOnlyList<Part>> parts)
    {
        var lines = order.Details.OrderBy(d => d.Id).ToList();
        var discounts = PromoShares.OfLines(order, lines);
        var refunded = new decimal[lines.Count];
        var units = lines.Select(d => d.Count).ToArray();
        var returns = new HashSet<int>();
        foreach (var refund in refunds)
        {
            // A return says which goods came back. Any other refund, and money for delivery, does not.
            var back = lines.Select(d => refund.Returned.Where(i => i.OrderDetailId == d.Id).Sum(i => i.Quantity)).ToArray();
            var left = lines.Select((d, i) => PromoShares.PaidFor(d, discounts[d.Id], d.Count) - refunded[i]).ToArray();
            var worth = back.Sum() == 0
                ? left
                : lines.Select((d, i) => back[i] == 0 ? 0 : Math.Min(left[i], PromoShares.PaidFor(d, discounts[d.Id], back[i]))).ToArray();
            var shares = PromoShares.Split(refund.Amount, worth);
            var isNewReturn = refund.ReturnRequestId is { } id && returns.Add(id);
            for (var i = 0; i < lines.Count; i++)
            {
                refunded[i] += shares[i];
                if (isNewReturn)
                    units[i] = Math.Max(0, units[i] - back[i]);
            }
        }

        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            var goods = parts[line.Id];
            var weights = goods.Select(p => p.Price * p.Units).ToList();
            var amounts = PromoShares.Share(Prices.Round(line.Price * line.Count), weights);
            var off = PromoShares.Share(discounts[line.Id], weights);
            var back = PromoShares.Share(refunded[i], weights);
            for (var part = 0; part < goods.Count; part++)
            {
                if (!earned.TryGetValue(goods[part].ProductId, out var product))
                    earned[goods[part].ProductId] = product = new Earned();
                product.Units += units[i] * goods[part].Units;
                product.Goods += amounts[part];
                product.Discount += off[part];
                product.Refunded += back[part];
                product.Orders.Add(order.Id);
            }
        }
    }

    private static async Task<byte[]> WriteAsync(
        AppDbContext db, Dictionary<int, Earned> earned, int orders, CancellationToken cancellationToken)
    {
        var ids = earned.Keys.ToList();
        var products = await db.Products.AsNoTracking()
            .Where(p => ids.Contains(p.Id))
            .Select(p => new { p.Id, p.Title, p.TitleAr, p.StoreCost })
            .ToDictionaryAsync(p => p.Id, cancellationToken);

        var rows = earned
            .Select(e =>
            {
                var product = products.GetValueOrDefault(e.Key);
                decimal? unitCost = product?.StoreCost is > 0 ? product.StoreCost : null;
                var cost = unitCost * e.Value.Units;
                return new { Id = e.Key, product?.Title, product?.TitleAr, UnitCost = unitCost, Cost = cost, Profit = e.Value.Revenue - cost, Sold = e.Value };
            })
            .OrderByDescending(r => r.Profit.HasValue)
            .ThenByDescending(r => r.Profit)
            .ThenByDescending(r => r.Sold.Revenue)
            .ToList();
        var costed = rows.Where(r => r.Profit.HasValue).ToList();
        var uncosted = rows.Where(r => !r.Profit.HasValue).ToList();
        var revenue = rows.Sum(r => r.Sold.Revenue);

        return CsvText.File(Header,
        [
            .. rows.Select(r => CsvText.Row(
                r.Id,
                r.Title ?? $"Product #{r.Id}",
                r.TitleAr ?? string.Empty,
                r.UnitCost,
                r.Sold.Units,
                r.Sold.Revenue,
                r.Cost,
                r.Profit,
                PerUnit(r.Sold.Revenue, r.Sold.Units),
                PerUnit(r.Profit, r.Sold.Units),
                r.Sold.Revenue > 0 ? r.Profit / r.Sold.Revenue * 100 : null,
                r.Sold.Orders.Count,
                r.Sold.Discount,
                r.Sold.Refunded)),
            string.Empty,
            "SUMMARY",
            CsvText.Row("Total Products", rows.Count),
            CsvText.Row("Total Quantity Sold", rows.Sum(r => r.Sold.Units)),
            CsvText.Row("Total Revenue", revenue),
            CsvText.Row("Total Cost", costed.Sum(r => r.Cost)),
            CsvText.Row("Total Profit", costed.Sum(r => r.Profit)),
            CsvText.Row("Total Orders", orders),
            CsvText.Row("Total Promo Discount", rows.Sum(r => r.Sold.Discount)),
            CsvText.Row("Total Refunded For Goods", rows.Sum(r => r.Sold.Refunded)),
            CsvText.Row("VAT Inside Total Revenue", Prices.VatIn(revenue)),
            CsvText.Row("Products Without A Store Cost (not in the profit)", uncosted.Count),
            CsvText.Row("Revenue Of Products Without A Store Cost", uncosted.Sum(r => r.Sold.Revenue))
        ]);
    }

    private static decimal? PerUnit(decimal? amount, int units) => units > 0 ? amount / units : null;
}
