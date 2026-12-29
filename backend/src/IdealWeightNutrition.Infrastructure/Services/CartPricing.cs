using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Contracts.Cart;
using IdealWeightNutrition.Domain.Cart;
using IdealWeightNutrition.Domain.Catalogue;
using IdealWeightNutrition.Domain.Promotions;
using IdealWeightNutrition.Infrastructure.Delivery;
using IdealWeightNutrition.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace IdealWeightNutrition.Infrastructure.Services;

/// <summary>A line as it was stored, for a signed-in customer or a guest.</summary>
/// <param name="FlashPrice">The flash price the customer last saw on this line; never what is charged.</param>
internal sealed record CartLineSource(
    string LineId,
    int ProductId,
    int? VariantId,
    int Qty,
    decimal? FlashPrice,
    int? ComboOfferId)
{
    public static CartLineSource Of(ShoppingCartLine line) =>
        new(line.Id.ToString(), line.ProductId, line.ProductVariantId, line.Count, line.FlashSalePrice, line.ComboOfferId);

    public static CartLineSource Of(GuestCartLine line) =>
        new(line.LineId.ToString(), line.ProductId, line.ProductVariantId, line.Quantity, line.FlashSalePrice, line.ComboOfferId);
}

/// <summary>What is in one cart, with the products it needs.</summary>
internal sealed record CartContents(
    string? UserId,
    string? GuestCartId,
    List<CartLineSource> Lines,
    Dictionary<int, Product> Products);

internal sealed record PricedLines(
    List<CartItemDto> Items,
    List<PromoCartLine> PromoLines,
    Dictionary<int, ComboOffer> Combos);

/// <summary>What is in the cart and what it costs now.</summary>
internal sealed class CartPricing(
    AppDbContext db,
    GuestCartStore guestCarts,
    CartPromo promo,
    IDateTimeProvider clock,
    OwnStockHolds ownHolds)
{
    public static readonly CartResponse Empty = new()
    {
        Items = Array.Empty<CartItemDto>(),
        ItemCount = 0,
        Subtotal = 0,
        Discount = 0,
        Total = 0
    };

    public async Task<CartResponse> GetAsync(string? userId, string? guestCartId, CancellationToken ct)
    {
        if (userId is not null)
        {
            await ChooseMissingVariantsAsync(userId, ct);
            guestCartId = null;
        }

        return await BuildAsync(await LoadAsync(userId, guestCartId, ct), ct);
    }

    /// <summary>The same for a guest cart that was just read or saved.</summary>
    public async Task<CartResponse> OfGuestAsync(string guestCartId, GuestCart guest, CancellationToken ct) =>
        await BuildAsync(await LoadAsync(null, guestCartId, guest.Items.Select(CartLineSource.Of).ToList(), ct), ct);

    public async Task<CartContents> LoadAsync(string? userId, string? guestCartId, CancellationToken ct)
    {
        List<CartLineSource> lines = [];
        if (userId is not null)
        {
            var stored = await db.ShoppingCartLines
                .AsNoTracking()
                .Where(c => c.ApplicationUserId == userId)
                .ToListAsync(ct);
            lines = stored.Select(CartLineSource.Of).ToList();
        }
        else if (!string.IsNullOrEmpty(guestCartId))
        {
            lines = (await guestCarts.GetAsync(guestCartId, ct)).Items.Select(CartLineSource.Of).ToList();
        }

        return await LoadAsync(userId, guestCartId, lines, ct);
    }

    public async Task<CartResponse> BuildAsync(CartContents cart, CancellationToken ct)
    {
        if (cart.Lines.Count == 0)
            return Empty;

        var priced = await PriceAsync(cart, ct);
        var items = priced.Items;
        var subtotal = items.Sum(i => i.LineTotal);
        var response = new CartResponse
        {
            Items = items,
            ItemCount = items.Sum(i => i.Quantity),
            Subtotal = subtotal,
            Discount = 0,
            Total = subtotal,
            FreeDelivery = BuildFreeDelivery(items, subtotal, cart.Products, priced.Combos)
        };

        return await promo.AddDiscountAsync(response, priced.PromoLines, cart.UserId, cart.GuestCartId, ct);
    }

    /// <summary>
    /// The current price of every line that can still be bought. The promo code is worked out from
    /// these same lines, so it never counts something the customer does not pay for.
    /// </summary>
    public async Task<PricedLines> PriceAsync(CartContents cart, CancellationToken ct)
    {
        var now = clock.Now;
        var flashPrices = await FlashPrices.LoadAsync(
            db,
            cart.Lines.Where(l => l.ComboOfferId is not > 0).Select(l => l.ProductId).Distinct().ToList(),
            now,
            () => ownHolds.LoadAsync(cart.UserId, cart.GuestCartId, ct),
            ct);
        var flashUsed = new Dictionary<int, int>();
        var combos = await LoadCombosAsync(cart.Lines, ct);
        var variantNames = await OrderLineNames.LoadVariantNamesAsync(
            db,
            cart.Lines.Where(l => l.ComboOfferId is not > 0)
                .Select(l => l.VariantId is > 0 ? l.VariantId
                    : cart.Products.TryGetValue(l.ProductId, out var p) ? CartAvailability.DefaultVariantOf(p) : null)
                .OfType<int>().Distinct().ToList(),
            ct);

        var items = new List<CartItemDto>();
        var promoLines = new List<PromoCartLine>();
        foreach (var line in cart.Lines)
        {
            if (line.ComboOfferId is > 0)
            {
                if (combos.TryGetValue(line.ComboOfferId.Value, out var combo)
                    && combo.IsActive && combo.StartDate <= now && combo.EndDate >= now)
                {
                    var (item, promoLine) = PriceCombo(line, combo, cart.Products);
                    items.Add(item);
                    promoLines.Add(promoLine);
                }

                continue;
            }

            if (!cart.Products.TryGetValue(line.ProductId, out var product))
                continue;

            var variantId = line.VariantId;
            if (variantId is not > 0 && CartAvailability.DefaultVariantOf(product) is { } defaultVariantId)
            {
                variantId = defaultVariantId;
                await SaveVariantAsync(line, defaultVariantId, cart, ct);
            }

            var (unitPrice, inStock, maxQty) = CartAvailability.PriceOf(product, variantId);
            var flash = flashPrices.Best(product.Id, variantId, unitPrice);
            if (flash is not null)
            {
                // More than the sale has left: the whole line stays at the normal price.
                var left = flash.Left - flashUsed.GetValueOrDefault(flash.ItemId);
                if (line.Qty > left)
                {
                    flash = null;
                }
                else
                {
                    flashUsed[flash.ItemId] = flash.Left - left + line.Qty;
                    unitPrice = flash.Price;
                    maxQty = Math.Min(maxQty, left);
                }
            }

            // Remembered, so the customer can be told if this price goes up later.
            if (flash is not null && (line.FlashPrice is null || line.FlashPrice > flash.Price))
                await SaveFlashPriceAsync(line, flash, cart, ct);
            var previousPrice = line.FlashPrice is { } seen && seen < unitPrice ? seen : (decimal?)null;
            var image = product.Images.OrderBy(i => i.DisplayOrder).FirstOrDefault()?.ImageUrl ?? product.ImageUrl;

            var variantName = variantId is > 0 ? variantNames.GetValueOrDefault(variantId.Value) : default;
            items.Add(new CartItemDto
            {
                LineId = line.LineId,
                ProductId = line.ProductId,
                ProductVariantId = variantId,
                FlashSaleItemId = flash?.ItemId,
                Title = product.Title,
                TitleAr = product.TitleAr,
                VariantName = variantName.En,
                VariantNameAr = variantName.Ar,
                Slug = product.GetSlug(),
                ImageUrl = image,
                Quantity = line.Qty,
                UnitPrice = unitPrice,
                PreviousUnitPrice = previousPrice,
                LineTotal = unitPrice * line.Qty,
                InStock = inStock,
                MaxQuantity = maxQty
            });

            var chosen = variantId is > 0
                ? product.Variants.FirstOrDefault(v => v.Id == variantId && !v.IsDeleted)
                : null;
            promoLines.Add(new PromoCartLine
            {
                ProductId = line.ProductId,
                ProductVariantId = variantId,
                FlashSaleItemId = flash?.ItemId,
                UnitPrice = unitPrice,
                Quantity = line.Qty,
                ListPrice = chosen is null ? product.ListPrice : chosen.Price,
                ProductListPrice = product.ListPrice
            });
        }

        return new PricedLines(items, promoLines, combos);
    }

    private static (CartItemDto Item, PromoCartLine PromoLine) PriceCombo(
        CartLineSource line, ComboOffer combo, Dictionary<int, Product> products)
    {
        var maxQty = ComboOfferService.CalculateMaxQuantity(combo, products);
        var inStock = ComboOfferService.IsInStock(combo, products);
        var listPrice = ComboOfferService.CalculateOriginalPrice(combo, products);
        var image = string.IsNullOrWhiteSpace(combo.ImageUrl)
            ? products.TryGetValue(line.ProductId, out var displayProduct)
                ? displayProduct.Images.OrderBy(img => img.DisplayOrder).FirstOrDefault()?.ImageUrl
                    ?? displayProduct.ImageUrl
                : string.Empty
            : combo.ImageUrl;

        return (
            new CartItemDto
            {
                LineId = line.LineId,
                ProductId = line.ProductId,
                ProductVariantId = line.VariantId,
                ComboOfferId = combo.Id,
                Title = combo.Name,
                TitleAr = combo.NameAr,
                Slug = combo.Id.ToString(),
                ImageUrl = image,
                Quantity = line.Qty,
                UnitPrice = combo.ComboPrice,
                LineTotal = combo.ComboPrice * line.Qty,
                InStock = inStock && line.Qty <= maxQty,
                MaxQuantity = maxQty
            },
            new PromoCartLine
            {
                ProductId = line.ProductId,
                ProductVariantId = line.VariantId,
                ComboOfferId = combo.Id,
                UnitPrice = combo.ComboPrice,
                Quantity = line.Qty,
                ListPrice = listPrice,
                ProductListPrice = listPrice
            });
    }

    /// <summary>
    /// Same rule as checkout (<see cref="DeliveryCalculator"/>): combo lines use the combo's
    /// settings, other lines their product's; the threshold applies to the pre-promo subtotal.
    /// The delivery charge itself depends on the city, so only progress is reported here.
    /// </summary>
    private static CartFreeDeliveryDto? BuildFreeDelivery(
        IReadOnlyList<CartItemDto> items,
        decimal subtotal,
        Dictionary<int, Product> products,
        Dictionary<int, ComboOffer> combos)
    {
        if (items.Count == 0)
            return null;

        var lines = items
            .Select(i =>
            {
                if (i.ComboOfferId is > 0)
                {
                    return combos.TryGetValue(i.ComboOfferId.Value, out var combo) && !combo.IsDeleted
                        ? new DeliveryLine(true, combo.AllowFreeDelivery, combo.FreeDeliveryMinimumAmount)
                        : DeliveryLine.Missing;
                }

                return products.TryGetValue(i.ProductId, out var product) && !product.IsDeleted
                    ? new DeliveryLine(true, product.AllowFreeDelivery, product.FreeDeliveryMinimumAmount)
                    : DeliveryLine.Missing;
            })
            .ToList();

        var quote = DeliveryCalculator.Calculate(lines, subtotal, baseCharge: 0);
        return new CartFreeDeliveryDto
        {
            Available = quote.AllLinesAllowFree,
            Threshold = quote.Threshold,
            Qualifies = quote.IsFree,
            AmountRemaining = quote.AmountRemainingForFree
        };
    }

    // ---- reading

    private async Task<CartContents> LoadAsync(
        string? userId, string? guestCartId, List<CartLineSource> lines, CancellationToken ct) =>
        new(userId, guestCartId, lines, lines.Count == 0 ? [] : await LoadProductsAsync(lines, userId, guestCartId, ct));

    private async Task<Dictionary<int, Product>> LoadProductsAsync(
        List<CartLineSource> lines, string? userId, string? guestCartId, CancellationToken ct)
    {
        var productIds = lines.Select(l => l.ProductId).Distinct().ToList();
        var comboIds = ComboIds(lines);
        if (comboIds.Count > 0)
        {
            var comboProductIds = await db.ComboOfferItems
                .AsNoTracking()
                .Where(i => comboIds.Contains(i.ComboOfferId) && !i.IsDeleted)
                .Select(i => i.ProductId)
                .Distinct()
                .ToListAsync(ct);

            productIds = productIds.Concat(comboProductIds).Distinct().ToList();
        }

        var products = await db.Products
            .AsNoTracking()
            .Include(p => p.Images.Where(i => i.ImageInfo == null))
            .Include(p => p.Variants.Where(v => !v.IsDeleted))
            .Where(p => productIds.Contains(p.Id) && !p.IsDeleted)
            .ToDictionaryAsync(p => p.Id, ct);
        OwnStockHolds.AddTo(products.Values, await ownHolds.LoadAsync(userId, guestCartId, ct));
        return products;
    }

    private async Task<Dictionary<int, ComboOffer>> LoadCombosAsync(List<CartLineSource> lines, CancellationToken ct)
    {
        var comboIds = ComboIds(lines);
        if (comboIds.Count == 0)
            return [];

        return await db.ComboOffers
            .AsNoTracking()
            .Include(c => c.Items.Where(i => !i.IsDeleted))
            .Where(c => comboIds.Contains(c.Id) && !c.IsDeleted)
            .ToDictionaryAsync(c => c.Id, ct);
    }

    private static List<int> ComboIds(List<CartLineSource> lines) =>
        lines.Where(l => l.ComboOfferId is > 0).Select(l => l.ComboOfferId!.Value).Distinct().ToList();

    // ---- what reading a cart writes down

    /// <summary>Gives lines from before options existed the option they are sold as now.</summary>
    private async Task ChooseMissingVariantsAsync(string userId, CancellationToken ct)
    {
        var lines = await db.ShoppingCartLines
            .Where(c => c.ApplicationUserId == userId && c.ProductVariantId == null && c.ComboOfferId == null)
            .ToListAsync(ct);

        if (lines.Count == 0)
            return;

        var productIds = lines.Select(l => l.ProductId).Distinct().ToList();
        var products = await db.Products
            .Include(p => p.Variants.Where(v => !v.IsDeleted))
            .Where(p => productIds.Contains(p.Id) && !p.IsDeleted)
            .ToDictionaryAsync(p => p.Id, ct);

        var changed = false;
        foreach (var line in lines)
        {
            if (products.TryGetValue(line.ProductId, out var product)
                && CartAvailability.DefaultVariantOf(product) is { } variantId)
            {
                line.ProductVariantId = variantId;
                changed = true;
            }
        }

        if (changed)
            await db.SaveChangesAsync(ct);
    }

    private async Task SaveVariantAsync(CartLineSource line, int variantId, CartContents cart, CancellationToken ct)
    {
        if (cart.UserId is not null && int.TryParse(line.LineId, out var lineId))
        {
            var stored = await db.ShoppingCartLines
                .FirstOrDefaultAsync(l => l.Id == lineId && l.ApplicationUserId == cart.UserId, ct);
            if (stored is not null && stored.ProductVariantId != variantId)
            {
                stored.ProductVariantId = variantId;
                await db.SaveChangesAsync(ct);
            }

            return;
        }

        await SaveGuestLineAsync(line, cart, l => l.ProductVariantId = variantId, ct);
    }

    private async Task SaveFlashPriceAsync(CartLineSource line, FlashPrice flash, CartContents cart, CancellationToken ct)
    {
        if (cart.UserId is not null && int.TryParse(line.LineId, out var lineId))
        {
            await db.ShoppingCartLines
                .Where(l => l.Id == lineId && l.ApplicationUserId == cart.UserId)
                .ExecuteUpdateAsync(
                    s => s.SetProperty(l => l.FlashSaleItemId, flash.ItemId).SetProperty(l => l.FlashSalePrice, flash.Price),
                    ct);
            return;
        }

        await SaveGuestLineAsync(line, cart, l => (l.FlashSaleItemId, l.FlashSalePrice) = (flash.ItemId, flash.Price), ct);
    }

    private async Task SaveGuestLineAsync(
        CartLineSource line, CartContents cart, Action<GuestCartLine> change, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(cart.GuestCartId) || !Guid.TryParse(line.LineId, out var lineId))
            return;

        using var turn = await GuestCartStore.LockAsync(cart.GuestCartId, ct);
        var guest = await guestCarts.GetAsync(cart.GuestCartId, ct);
        if (guest.Items.FirstOrDefault(i => i.LineId == lineId) is not { } stored)
            return;

        change(stored);
        await guestCarts.SaveAsync(cart.GuestCartId, guest, ct);
    }
}
