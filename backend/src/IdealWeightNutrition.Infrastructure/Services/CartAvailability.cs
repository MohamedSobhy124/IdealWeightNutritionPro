using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Domain.Catalogue;
using IdealWeightNutrition.Domain.Promotions;
using IdealWeightNutrition.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace IdealWeightNutrition.Infrastructure.Services;

/// <summary>What a customer can put in the cart right now, and how much of it.</summary>
internal sealed class CartAvailability(AppDbContext db, IDateTimeProvider clock, OwnStockHolds ownHolds)
{
    public async Task<Product?> LoadProductAsync(int productId, string? userId, string? guestCartId, CancellationToken ct)
    {
        // Not tracked: the customer's own held units are added to the counts below.
        var product = await db.Products
            .AsNoTracking()
            .Include(p => p.Variants.Where(v => !v.IsDeleted))
            .FirstOrDefaultAsync(p => p.Id == productId && !p.IsDeleted, ct);
        if (product is not null)
            OwnStockHolds.AddTo([product], await ownHolds.LoadAsync(userId, guestCartId, ct));
        return product;
    }

    /// <summary>
    /// Checks the new quantity of a line and returns the flash price it gets, or null for the normal
    /// price. A line cannot grow past what the sale has left; one that already was larger keeps the
    /// normal price.
    /// </summary>
    public async Task<FlashPrice?> CheckQuantityAsync(
        Product product,
        int? variantId,
        int quantity,
        int currentQuantity,
        string? userId,
        string? guestCartId,
        CancellationToken ct)
    {
        var (normalPrice, inStock, maxQty) = PriceOf(product, variantId);
        var flashPrices = await FlashPrices.LoadAsync(
            db, [product.Id], clock.Now, () => ownHolds.LoadAsync(userId, guestCartId, ct), ct);
        var flash = flashPrices.Best(product.Id, variantId, normalPrice);

        if (inStock && flash is not null && flash.Left < maxQty && quantity > flash.Left && quantity > currentQuantity)
            throw new InvalidOperationException($"Only {flash.Left} item(s) available for this flash sale.");
        if (!inStock || quantity > maxQty)
            throw new InvalidOperationException($"Only {maxQty} item(s) available in stock.");

        return flash is not null && quantity <= flash.Left ? flash : null;
    }

    /// <summary>Refuses a combo that is over, sold out or short of this quantity; returns the product that stands for it.</summary>
    public async Task<ComboOfferItem> CheckComboAsync(
        int comboOfferId,
        int quantity,
        string? userId,
        string? guestCartId,
        CancellationToken ct)
    {
        var now = clock.Now;
        var combo = await db.ComboOffers
            .Include(c => c.Items.Where(i => !i.IsDeleted))
            .FirstOrDefaultAsync(
                c => c.Id == comboOfferId && !c.IsDeleted && c.IsActive && c.StartDate <= now && c.EndDate >= now,
                ct)
            ?? throw new InvalidOperationException("Combo offer not found or no longer active.");

        var firstItem = combo.Items
            .OrderBy(i => i.DisplayOrder)
            .ThenBy(i => i.Id)
            .FirstOrDefault()
            ?? throw new InvalidOperationException("Combo offer has no products.");

        var productIds = combo.Items.Select(i => i.ProductId).Distinct().ToList();
        var products = await db.Products
            .AsNoTracking()
            .Include(p => p.Variants.Where(v => !v.IsDeleted))
            .Where(p => productIds.Contains(p.Id) && !p.IsDeleted)
            .ToDictionaryAsync(p => p.Id, ct);
        OwnStockHolds.AddTo(products.Values, await ownHolds.LoadAsync(userId, guestCartId, ct));

        if (!ComboOfferService.IsInStock(combo, products))
            throw new InvalidOperationException("This combo is out of stock.");

        var maxQty = ComboOfferService.CalculateMaxQuantity(combo, products);
        if (maxQty <= 0)
            throw new InvalidOperationException("This combo is sold out.");
        if (quantity > maxQty)
            throw new InvalidOperationException($"Only {maxQty} combo(s) available.");

        return firstItem;
    }

    /// <summary>Someone who clicked a flash sale that is over must hear that, not get the normal price.</summary>
    public async Task EnsureFlashSaleRunsAsync(
        int flashSaleItemId,
        int productId,
        int? variantId,
        CancellationToken ct)
    {
        var item = await db.FlashSaleItems
            .AsNoTracking()
            .Include(i => i.FlashSale)
            .FirstOrDefaultAsync(i => i.Id == flashSaleItemId && !i.IsDeleted, ct)
            ?? throw new InvalidOperationException("Flash sale item not found.");

        if (item.ProductId != productId)
            throw new InvalidOperationException("Flash sale item does not match the product.");

        if (item.ProductVariantId != variantId)
            throw new InvalidOperationException("Flash sale item does not match the selected variant.");

        var sale = item.FlashSale
            ?? throw new InvalidOperationException("Flash sale not found.");

        if (sale.IsDeleted || !sale.IsActive)
            throw new InvalidOperationException("This flash sale is not active.");

        var now = clock.Now;
        if (now < sale.StartDate || now > sale.EndDate)
            throw new InvalidOperationException("This flash sale has ended.");

        if (item.FlashSaleQuantity <= 0)
            throw new InvalidOperationException("This flash sale item is sold out.");
    }

    /// <summary>The option that was asked for, or else the cheapest one in stock.</summary>
    public static int? VariantOf(Product product, int? requestedVariantId) =>
        requestedVariantId is > 0 ? requestedVariantId : DefaultVariantOf(product);

    public static int? DefaultVariantOf(Product product) =>
        product.ProductType == ProductType.Variable
            ? product.Variants.Where(v => !v.IsDeleted && v.StockQuantity > 0).MinBy(v => v.Price)?.Id
            : null;

    /// <summary>The normal price, without flash sales.</summary>
    public static (decimal UnitPrice, bool InStock, int MaxQty) PriceOf(Product product, int? variantId)
    {
        if (variantId is > 0)
        {
            var variant = product.Variants.FirstOrDefault(v => v.Id == variantId && !v.IsDeleted);
            if (variant is null)
                return (product.Price, false, 0);

            return (variant.Price, variant.StockQuantity > 0, Math.Max(variant.StockQuantity, 0));
        }

        if (product.ProductType == ProductType.Variable)
        {
            var inStock = product.Variants.Where(v => !v.IsDeleted && v.StockQuantity > 0).ToList();
            if (inStock.Count == 0)
                return (product.Price, false, 0);

            var cheapest = inStock.MinBy(v => v.Price)!;
            return (cheapest.Price, true, inStock.Max(v => v.StockQuantity));
        }

        return (product.Price, product.StockQuantity > 0, Math.Max(product.StockQuantity, 0));
    }
}
