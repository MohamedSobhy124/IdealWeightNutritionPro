using IdealWeightNutrition.Domain.Promotions;
using IdealWeightNutrition.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace IdealWeightNutrition.Infrastructure.Services;

/// <param name="Left">Units still sold at this price, counting those the customer's own unpaid order holds.</param>
internal sealed record FlashPrice(int ItemId, int? VariantId, decimal Price, int Left);

/// <summary>
/// The flash sale prices that apply right now. The cart asks here every time it is read, so a price
/// that is shown is the price that is charged, however the product was added.
/// </summary>
internal sealed class FlashPrices
{
    private readonly ILookup<int, FlashPrice> _byProduct;

    private FlashPrices(ILookup<int, FlashPrice> byProduct) => _byProduct = byProduct;

    /// <summary>Items of sales that are switched on and within their dates.</summary>
    public static IQueryable<FlashSaleItem> Running(AppDbContext db, DateTime now) =>
        db.FlashSaleItems
            .AsNoTracking()
            .Where(i => !i.IsDeleted
                && i.FlashSale != null
                && !i.FlashSale.IsDeleted
                && i.FlashSale.IsActive
                && i.FlashSale.StartDate <= now
                && i.FlashSale.EndDate >= now);

    public static async Task<FlashPrices> LoadAsync(
        AppDbContext db,
        IReadOnlyCollection<int> productIds,
        DateTime now,
        Func<Task<Dictionary<StockKey, int>>> loadOwnHolds,
        CancellationToken cancellationToken)
    {
        var items = productIds.Count == 0
            ? []
            : await Running(db, now).Where(i => productIds.Contains(i.ProductId)).ToListAsync(cancellationToken);
        var held = items.Count == 0 ? [] : await loadOwnHolds();

        return new FlashPrices(items
            .Select(i => (i.ProductId, Price: new FlashPrice(
                i.Id,
                i.ProductVariantId is > 0 ? i.ProductVariantId : null,
                i.FlashSalePrice,
                i.FlashSaleQuantity + held.GetValueOrDefault(new StockKey(StockKind.FlashSale, i.Id)))))
            .Where(i => i.Price.Left > 0)
            .ToLookup(i => i.ProductId, i => i.Price));
    }

    /// <summary>
    /// The lowest running price of this product, or null when none is below its normal price. A sale
    /// item without a variant counts for every variant, as it is shown on the product cards.
    /// </summary>
    public FlashPrice? Best(int productId, int? variantId, double normalPrice) =>
        _byProduct[productId]
            .Where(p => (p.VariantId is null || p.VariantId == variantId) && (double)p.Price < normalPrice)
            .OrderBy(p => p.Price)
            .ThenBy(p => p.ItemId)
            .FirstOrDefault();
}
