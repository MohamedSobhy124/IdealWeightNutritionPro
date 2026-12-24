using System.Linq.Expressions;
using IdealWeightNutrition.Domain.Catalogue;
using IdealWeightNutrition.Domain.Checkout;
using IdealWeightNutrition.Domain.Constants;
using IdealWeightNutrition.Domain.Promotions;
using IdealWeightNutrition.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace IdealWeightNutrition.Infrastructure.Services;

/// <summary>Counts are always locked in this order (then by id), so two orders cannot deadlock.</summary>
internal enum StockKind
{
    FlashSale,
    Product,
    Variant
}

internal readonly record struct StockKey(StockKind Kind, int Id);

/// <summary>One count that a line moves.</summary>
/// <param name="Required">
/// False for a count that only follows along and never blocks a sale: a variant product's own
/// count (its variants decide) and an optional combo item.
/// </param>
internal readonly record struct StockPart(StockKey Key, int PerUnit, bool Required);

internal static class StockParts
{
    public static IReadOnlyList<StockPart> Of(int productId, int? variantId, int? flashSaleItemId, ComboOffer? combo)
    {
        var parts = new List<StockPart>();

        void Goods(int product, int? variant, int perUnit, bool required)
        {
            if (variant is > 0)
                parts.Add(new StockPart(new StockKey(StockKind.Variant, variant.Value), perUnit, required));
            parts.Add(new StockPart(new StockKey(StockKind.Product, product), perUnit, required && variant is not > 0));
        }

        if (combo is not null)
        {
            var required = combo.RequiredItems();
            foreach (var item in combo.Items.Where(i => !i.IsDeleted && i.Quantity > 0))
                Goods(item.ProductId, item.ProductVariantId, item.Quantity, required.Contains(item));
        }
        else
        {
            if (flashSaleItemId is > 0)
                parts.Add(new StockPart(new StockKey(StockKind.FlashSale, flashSaleItemId.Value), 1, true));
            Goods(productId, variantId, 1, true);
        }

        return parts
            .GroupBy(p => p.Key)
            .Select(g => new StockPart(g.Key, g.Sum(p => p.PerUnit), g.Any(p => p.Required)))
            .ToList();
    }
}

internal sealed record OrderStockLine(
    int OrderId,
    int DetailId,
    int ProductId,
    int? ComboOfferId,
    int Count,
    int Short,
    IReadOnlyList<StockPart> Parts);

internal static class OrderStockQueries
{
    public static async Task<List<OrderStockLine>> LoadStockLinesAsync(
        this AppDbContext db,
        Expression<Func<OrderDetail, bool>> where,
        CancellationToken cancellationToken)
    {
        var details = await db.OrderDetails.AsNoTracking()
            .Where(where)
            .OrderBy(d => d.Id)
            .ToListAsync(cancellationToken);
        return await db.ToStockLinesAsync(details, cancellationToken);
    }

    public static async Task<List<OrderStockLine>> ToStockLinesAsync(
        this AppDbContext db,
        IReadOnlyList<OrderDetail> details,
        CancellationToken cancellationToken)
    {
        var comboIds = details
            .Where(d => d.ComboOfferId is > 0)
            .Select(d => d.ComboOfferId!.Value)
            .Distinct()
            .ToList();
        var combos = comboIds.Count == 0
            ? new Dictionary<int, ComboOffer>()
            : await db.ComboOffers.AsNoTracking()
                .Include(c => c.Items.Where(i => !i.IsDeleted))
                .Where(c => comboIds.Contains(c.Id))
                .ToDictionaryAsync(c => c.Id, cancellationToken);

        return details
            .Select(d => new OrderStockLine(
                d.OrderHeaderId,
                d.Id,
                d.ProductId,
                d.ComboOfferId,
                d.Count,
                d.StockShort,
                StockParts.Of(
                    d.ProductId,
                    d.ProductVariantId,
                    d.FlashSaleItemId,
                    d.ComboOfferId is > 0 ? combos.GetValueOrDefault(d.ComboOfferId.Value) : null)))
            .ToList();
    }

    /// <summary>
    /// Makes other stock changes of this product wait until the surrounding transaction ends. The
    /// product row always comes before its variants, as in <see cref="StockKind"/>.
    /// </summary>
    public static Task LockProductAsync(this AppDbContext db, int productId, CancellationToken cancellationToken) =>
        db.Products
            .Where(p => p.Id == productId)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.StockQuantity, p => p.StockQuantity), cancellationToken);

    /// <summary>Sets a variant product's own count to the total of its variants.</summary>
    public static Task SumVariantStockAsync(this AppDbContext db, int productId, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlAsync(
            $"""
            UPDATE p
            SET [StockQuantity] = (
                SELECT COALESCE(SUM(v.[StockQuantity]), 0)
                FROM [ProductVariants] v
                WHERE v.[ProductId] = p.[Id] AND v.[IsDeleted] = 0)
            FROM [Products] p
            WHERE p.[Id] = {productId} AND p.[ProductType] = {(int)ProductType.Variable}
            """,
            cancellationToken);
}

/// <summary>
/// Stock that a customer's own unpaid online orders are holding. Someone who comes back from the
/// payment page to try again must still be able to buy the unit they were holding themselves.
/// </summary>
internal sealed class OwnStockHolds(AppDbContext db, GuestCartStore guestCarts)
{
    public async Task<IReadOnlyList<int>> FindOrdersAsync(string? userId, string? guestCartId, CancellationToken cancellationToken)
    {
        var guestOrders = string.IsNullOrEmpty(guestCartId)
            ? []
            : (await guestCarts.GetAsync(guestCartId, cancellationToken)).OpenOrderIds;
        if (userId is null && guestOrders.Count == 0)
            return [];

        return await db.OrderHeaders.AsNoTracking()
            .Where(o => (userId != null && o.ApplicationUserId == userId) || guestOrders.Contains(o.Id))
            .Where(o => o.StockTaken == true
                && o.OrderStatus == OrderStatuses.Pending
                && o.PaymentStatus == PaymentStatuses.Pending
                && (o.PaymentMethod == PaymentMethods.Geidea
                    || o.PaymentMethod == PaymentMethods.Tamara
                    || o.PaymentMethod == PaymentMethods.Tabby))
            .OrderBy(o => o.Id)
            .Select(o => o.Id)
            .ToListAsync(cancellationToken);
    }

    public async Task<Dictionary<StockKey, int>> LoadAsync(string? userId, string? guestCartId, CancellationToken cancellationToken) =>
        await LoadAsync(await FindOrdersAsync(userId, guestCartId, cancellationToken), cancellationToken);

    public async Task<Dictionary<StockKey, int>> LoadAsync(IReadOnlyList<int> orderIds, CancellationToken cancellationToken)
    {
        if (orderIds.Count == 0)
            return [];

        var held = new Dictionary<StockKey, int>();
        foreach (var line in await db.LoadStockLinesAsync(d => orderIds.Contains(d.OrderHeaderId), cancellationToken))
        {
            foreach (var part in line.Parts)
                held[part.Key] = held.GetValueOrDefault(part.Key) + (part.PerUnit * (line.Count - line.Short));
        }

        return held;
    }

    /// <summary>Adds the held units to products that were read for display (never to tracked entities).</summary>
    public static void AddTo(IEnumerable<Product> untrackedProducts, IReadOnlyDictionary<StockKey, int> held)
    {
        if (held.Count == 0)
            return;

        foreach (var product in untrackedProducts)
        {
            product.StockQuantity += held.GetValueOrDefault(new StockKey(StockKind.Product, product.Id));
            foreach (var variant in product.Variants)
                variant.StockQuantity += held.GetValueOrDefault(new StockKey(StockKind.Variant, variant.Id));
        }
    }
}
