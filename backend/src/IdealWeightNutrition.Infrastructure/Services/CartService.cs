using System.Text.Json;
using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Contracts.Cart;
using IdealWeightNutrition.Domain.Cart;
using IdealWeightNutrition.Domain.Catalogue;
using IdealWeightNutrition.Domain.Promotions;
using IdealWeightNutrition.Infrastructure.Delivery;
using IdealWeightNutrition.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;

namespace IdealWeightNutrition.Infrastructure.Services;

internal sealed class GuestCartStore(IDistributedCache cache)
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private static string Key(string cartId) => $"guest-cart:{cartId}";

    public async Task<GuestCart> GetAsync(string cartId, CancellationToken ct)
    {
        var json = await cache.GetStringAsync(Key(cartId), ct);
        return string.IsNullOrEmpty(json)
            ? new GuestCart()
            : JsonSerializer.Deserialize<GuestCart>(json, JsonOptions) ?? new GuestCart();
    }

    public Task SaveAsync(string cartId, GuestCart cart, CancellationToken ct)
    {
        var json = JsonSerializer.Serialize(cart, JsonOptions);
        return cache.SetStringAsync(
            Key(cartId),
            json,
            new DistributedCacheEntryOptions { SlidingExpiration = TimeSpan.FromDays(14) },
            ct);
    }

    public Task RemoveAsync(string cartId, CancellationToken ct) =>
        cache.RemoveAsync(Key(cartId), ct);
}

internal sealed class CartService : ICartService
{
    private readonly AppDbContext _db;
    private readonly GuestCartStore _guestCarts;
    private readonly AppliedPromoStore _promos;
    private readonly IPromoCodeService _promoCodes;
    private readonly IDateTimeProvider _clock;
    private readonly OwnStockHolds _ownHolds;

    public CartService(
        AppDbContext db,
        GuestCartStore guestCarts,
        AppliedPromoStore promos,
        IPromoCodeService promoCodes,
        IDateTimeProvider clock,
        OwnStockHolds ownHolds)
    {
        _db = db;
        _guestCarts = guestCarts;
        _promos = promos;
        _promoCodes = promoCodes;
        _clock = clock;
        _ownHolds = ownHolds;
    }

    public async Task RememberOpenOrderAsync(string? guestCartId, int orderId, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(guestCartId))
            return;

        var guest = await _guestCarts.GetAsync(guestCartId, ct);
        guest.OpenOrderIds = guest.OpenOrderIds.Append(orderId).TakeLast(5).ToList();
        await _guestCarts.SaveAsync(guestCartId, guest, ct);
    }

    public string CreateGuestCartId() => Guid.NewGuid().ToString("N");

    public Task<CartResponse> GetCartAsync(string? userId, string? guestCartId, CancellationToken ct = default) =>
        userId is not null ? GetUserCartAsync(userId, ct) : GetGuestCartAsync(guestCartId, ct);

    public async Task<CartResponse> AddItemAsync(
        string? userId,
        string? guestCartId,
        AddCartItemRequest request,
        CancellationToken ct = default)
    {
        if (request.Quantity < 1)
            throw new InvalidOperationException("Quantity must be at least 1.");

        if (request.ComboOfferId is > 0)
        {
            if (request.FlashSaleItemId is > 0)
                throw new InvalidOperationException("Cannot combine flash sale and combo offer on one line.");
            return await AddComboItemAsync(userId, guestCartId, request.ComboOfferId.Value, request.Quantity, ct);
        }

        // Someone who clicked a flash sale that is over must hear that, not get the normal price.
        if (request.FlashSaleItemId is > 0)
            await EnsureFlashSaleRunsAsync(request.FlashSaleItemId.Value, request.ProductId, request.ProductVariantId, ct);

        var product = await LoadProductAsync(request.ProductId, userId, guestCartId, ct)
            ?? throw new InvalidOperationException("Product not found.");

        var variantId = ResolveVariantId(product, request.ProductVariantId);

        if (userId is not null)
        {
            var existing = await _db.ShoppingCartLines.FirstOrDefaultAsync(
                c => c.ApplicationUserId == userId
                    && c.ProductId == request.ProductId
                    && c.ProductVariantId == variantId
                    && c.ComboOfferId == null,
                ct);
            var quantity = (existing?.Count ?? 0) + request.Quantity;
            var flash = await CheckQuantityAsync(product, variantId, quantity, currentQuantity: 0, userId, guestCartId, ct);

            if (existing is null)
            {
                existing = new ShoppingCartLine
                {
                    ProductId = request.ProductId,
                    ApplicationUserId = userId,
                    ProductVariantId = variantId
                };
                _db.ShoppingCartLines.Add(existing);
            }

            existing.Count = quantity;
            existing.FlashSaleItemId = flash?.ItemId;
            existing.FlashSalePrice = flash?.Price;
            await _db.SaveChangesAsync(ct);
            return await GetUserCartAsync(userId, ct);
        }

        guestCartId ??= CreateGuestCartId();
        var guest = await _guestCarts.GetAsync(guestCartId, ct);
        var line = guest.Items.FirstOrDefault(i =>
            i.ProductId == request.ProductId
            && i.ProductVariantId == variantId
            && i.ComboOfferId == null);
        var guestQuantity = (line?.Quantity ?? 0) + request.Quantity;
        var guestFlash = await CheckQuantityAsync(product, variantId, guestQuantity, currentQuantity: 0, userId, guestCartId, ct);

        if (line is null)
        {
            line = new GuestCartLine
            {
                LineId = Guid.NewGuid(),
                ProductId = request.ProductId,
                ProductVariantId = variantId
            };
            guest.Items.Add(line);
        }

        line.Quantity = guestQuantity;
        line.FlashSaleItemId = guestFlash?.ItemId;
        line.FlashSalePrice = guestFlash?.Price;
        await _guestCarts.SaveAsync(guestCartId, guest, ct);
        return await BuildGuestResponseAsync(guestCartId, guest, ct);
    }

    private async Task<CartResponse> AddComboItemAsync(
        string? userId,
        string? guestCartId,
        int comboOfferId,
        int quantity,
        CancellationToken ct)
    {
        var (combo, firstItem, maxQty) = await ResolveComboOfferAsync(comboOfferId, userId, guestCartId, ct);

        if (userId is not null)
        {
            var existing = await _db.ShoppingCartLines.FirstOrDefaultAsync(
                c => c.ApplicationUserId == userId && c.ComboOfferId == comboOfferId,
                ct);

            var newQty = (existing?.Count ?? 0) + quantity;
            if (newQty > maxQty)
                throw new InvalidOperationException($"Only {maxQty} combo(s) available.");

            if (existing is not null)
                existing.Count = newQty;
            else
            {
                _db.ShoppingCartLines.Add(new ShoppingCartLine
                {
                    ProductId = firstItem.ProductId,
                    ProductVariantId = firstItem.ProductVariantId,
                    Count = quantity,
                    ApplicationUserId = userId,
                    ComboOfferId = comboOfferId
                });
            }

            await _db.SaveChangesAsync(ct);
            return await GetUserCartAsync(userId, ct);
        }

        guestCartId ??= CreateGuestCartId();
        var guest = await _guestCarts.GetAsync(guestCartId, ct);
        var line = guest.Items.FirstOrDefault(i => i.ComboOfferId == comboOfferId);

        var guestNewQty = (line?.Quantity ?? 0) + quantity;
        if (guestNewQty > maxQty)
            throw new InvalidOperationException($"Only {maxQty} combo(s) available.");

        if (line is not null)
            line.Quantity = guestNewQty;
        else
        {
            guest.Items.Add(new GuestCartLine
            {
                LineId = Guid.NewGuid(),
                ProductId = firstItem.ProductId,
                ProductVariantId = firstItem.ProductVariantId,
                ComboOfferId = comboOfferId,
                Quantity = quantity
            });
        }

        await _guestCarts.SaveAsync(guestCartId, guest, ct);
        return await BuildGuestResponseAsync(guestCartId, guest, ct);
    }

    public async Task<CartResponse> UpdateItemAsync(
        string? userId,
        string? guestCartId,
        string lineId,
        UpdateCartItemRequest request,
        CancellationToken ct = default)
    {
        if (userId is not null)
        {
            if (!int.TryParse(lineId, out var dbId))
                throw new InvalidOperationException("Invalid cart line.");

            var line = await _db.ShoppingCartLines.FirstOrDefaultAsync(
                c => c.Id == dbId && c.ApplicationUserId == userId, ct)
                ?? throw new InvalidOperationException("Cart item not found.");

            if (request.Quantity <= 0)
            {
                _db.ShoppingCartLines.Remove(line);
            }
            else
            {
                if (line.ComboOfferId is > 0)
                {
                    var (_, _, maxQty) = await ResolveComboOfferAsync(line.ComboOfferId.Value, userId, null, ct);
                    if (request.Quantity > maxQty)
                        throw new InvalidOperationException($"Only {maxQty} combo(s) available.");
                }
                else
                {
                    var product = await LoadProductAsync(line.ProductId, userId, null, ct)
                        ?? throw new InvalidOperationException("Product not found.");
                    var flash = await CheckQuantityAsync(
                        product, line.ProductVariantId, request.Quantity, line.Count, userId, null, ct);
                    line.FlashSaleItemId = flash?.ItemId;
                    line.FlashSalePrice = flash?.Price;
                }

                line.Count = request.Quantity;
            }

            await _db.SaveChangesAsync(ct);
            return await GetUserCartAsync(userId, ct);
        }

        if (string.IsNullOrEmpty(guestCartId))
            throw new InvalidOperationException("Cart not found.");

        var guest = await _guestCarts.GetAsync(guestCartId, ct);
        var guestLine = guest.Items.FirstOrDefault(i => i.LineId.ToString() == lineId)
            ?? throw new InvalidOperationException("Cart item not found.");

        if (request.Quantity <= 0)
            guest.Items.Remove(guestLine);
        else
        {
            if (guestLine.ComboOfferId is > 0)
            {
                var (_, _, maxQty) = await ResolveComboOfferAsync(guestLine.ComboOfferId.Value, null, guestCartId, ct);
                if (request.Quantity > maxQty)
                    throw new InvalidOperationException($"Only {maxQty} combo(s) available.");
            }
            else
            {
                var product = await LoadProductAsync(guestLine.ProductId, null, guestCartId, ct)
                    ?? throw new InvalidOperationException("Product not found.");
                var flash = await CheckQuantityAsync(
                    product, guestLine.ProductVariantId, request.Quantity, guestLine.Quantity, null, guestCartId, ct);
                guestLine.FlashSaleItemId = flash?.ItemId;
                guestLine.FlashSalePrice = flash?.Price;
            }

            guestLine.Quantity = request.Quantity;
        }

        await _guestCarts.SaveAsync(guestCartId, guest, ct);
        return await BuildGuestResponseAsync(guestCartId, guest, ct);
    }

    public async Task<CartResponse> RemoveItemAsync(
        string? userId,
        string? guestCartId,
        string lineId,
        CancellationToken ct = default) =>
        await UpdateItemAsync(userId, guestCartId, lineId, new UpdateCartItemRequest { Quantity = 0 }, ct);

    public async Task<CartResponse> ClearCartAsync(
        string? userId,
        string? guestCartId,
        CancellationToken ct = default)
    {
        if (userId is not null)
        {
            var lines = await _db.ShoppingCartLines.Where(c => c.ApplicationUserId == userId).ToListAsync(ct);
            _db.ShoppingCartLines.RemoveRange(lines);
            await _db.SaveChangesAsync(ct);
            await ClearStoredPromoAsync(userId, guestCartId, ct);
            return EmptyCart();
        }

        if (!string.IsNullOrEmpty(guestCartId))
        {
            await _guestCarts.RemoveAsync(guestCartId, ct);
            await ClearStoredPromoAsync(userId, guestCartId, ct);
        }

        return EmptyCart();
    }

    public async Task<CartResponse> ApplyPromoAsync(
        string? userId,
        string? guestCartId,
        ApplyPromoRequest request,
        CancellationToken ct = default)
    {
        var (lines, products) = await LoadCartSourcesAsync(userId, guestCartId, ct);
        if (lines.Count == 0)
            throw new InvalidOperationException("Your cart is empty.");

        var priced = await PriceLinesAsync(lines, products, userId, guestCartId, ct);
        var validation = await _promoCodes.ValidateAndCalculateAsync(
            request.Code, priced.PromoLines, await PromoCustomerAsync(userId, guestCartId, ct), ct);
        if (!validation.IsValid)
            throw new InvalidOperationException(validation.Message ?? "Invalid promo code.");

        var key = GetPromoKey(userId, guestCartId);
        if (key is null)
            throw new InvalidOperationException("Cart not found.");

        await _promos.SaveAsync(
            key.Value.scope,
            key.Value.id,
            new AppliedPromo { PromoCodeId = validation.Promo!.Id, Code = validation.Promo.Code },
            ct);

        return await BuildCartResponseAsync(lines, products, userId, guestCartId, ct);
    }

    public async Task<CartResponse> RemovePromoAsync(
        string? userId,
        string? guestCartId,
        CancellationToken ct = default)
    {
        await ClearStoredPromoAsync(userId, guestCartId, ct);
        return await GetCartAsync(userId, guestCartId, ct);
    }

    public async Task<CartResponse> MergeGuestCartAsync(
        string userId,
        string? guestCartId,
        CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(guestCartId))
            return await GetUserCartAsync(userId, ct);

        var guest = await _guestCarts.GetAsync(guestCartId, ct);
        if (guest.Items.Count == 0)
        {
            await _guestCarts.RemoveAsync(guestCartId, ct);
            return await GetUserCartAsync(userId, ct);
        }

        var userLines = await _db.ShoppingCartLines
            .Where(c => c.ApplicationUserId == userId)
            .ToListAsync(ct);

        foreach (var guestItem in guest.Items)
        {
            if (guestItem.ComboOfferId is > 0)
            {
                try
                {
                    var (_, firstItem, maxQty) = await ResolveComboOfferAsync(guestItem.ComboOfferId.Value, userId, guestCartId, ct);
                    var existingCombo = userLines.FirstOrDefault(l => l.ComboOfferId == guestItem.ComboOfferId);
                    var newQty = (existingCombo?.Count ?? 0) + guestItem.Quantity;
                    if (newQty > maxQty)
                        continue;

                    if (existingCombo is not null)
                        existingCombo.Count = newQty;
                    else
                    {
                        _db.ShoppingCartLines.Add(new ShoppingCartLine
                        {
                            ProductId = firstItem.ProductId,
                            ProductVariantId = firstItem.ProductVariantId,
                            Count = guestItem.Quantity,
                            ApplicationUserId = userId,
                            ComboOfferId = guestItem.ComboOfferId
                        });
                    }
                }
                catch (InvalidOperationException)
                {
                    continue;
                }

                continue;
            }

            var exists = userLines.Any(l =>
                l.ProductId == guestItem.ProductId
                && l.ProductVariantId == guestItem.ProductVariantId
                && l.ComboOfferId == null);

            if (exists)
                continue;

            var product = await LoadProductAsync(guestItem.ProductId, userId, guestCartId, ct);
            if (product is null)
                continue;

            var variantId = ResolveVariantId(product, guestItem.ProductVariantId);

            try
            {
                await CheckQuantityAsync(product, variantId, guestItem.Quantity, guestItem.Quantity, userId, guestCartId, ct);
            }
            catch (InvalidOperationException)
            {
                continue;
            }

            _db.ShoppingCartLines.Add(new ShoppingCartLine
            {
                ProductId = guestItem.ProductId,
                Count = guestItem.Quantity,
                ApplicationUserId = userId,
                ProductVariantId = variantId,
                FlashSaleItemId = guestItem.FlashSaleItemId,
                FlashSalePrice = guestItem.FlashSalePrice
            });
        }

        await _db.SaveChangesAsync(ct);

        var guestPromoKey = GetPromoKey(null, guestCartId);
        if (guestPromoKey is not null)
        {
            var guestPromo = await _promos.GetAsync(guestPromoKey.Value.scope, guestPromoKey.Value.id, ct);
            if (guestPromo is not null)
            {
                var userKey = GetPromoKey(userId, null);
                if (userKey is not null)
                {
                    await _promos.SaveAsync(userKey.Value.scope, userKey.Value.id, guestPromo, ct);
                    await _promos.RemoveAsync(guestPromoKey.Value.scope, guestPromoKey.Value.id, ct);
                }
            }
        }

        await _guestCarts.RemoveAsync(guestCartId, ct);
        return await GetUserCartAsync(userId, ct);
    }

    private async Task<(List<CartLineSource> lines, Dictionary<int, Product> products)> LoadCartSourcesAsync(
        string? userId,
        string? guestCartId,
        CancellationToken ct)
    {
        List<CartLineSource> lines;
        if (userId is not null)
        {
            var dbLines = await _db.ShoppingCartLines
                .AsNoTracking()
                .Where(c => c.ApplicationUserId == userId)
                .ToListAsync(ct);

            lines = dbLines.Select(l => new CartLineSource(
                l.Id.ToString(),
                l.ProductId,
                l.ProductVariantId,
                l.Count,
                l.FlashSalePrice,
                l.FlashSaleItemId,
                l.ComboOfferId)).ToList();
        }
        else if (!string.IsNullOrEmpty(guestCartId))
        {
            var guest = await _guestCarts.GetAsync(guestCartId, ct);
            lines = guest.Items.Select(i => new CartLineSource(
                i.LineId.ToString(),
                i.ProductId,
                i.ProductVariantId,
                i.Quantity,
                i.FlashSalePrice,
                i.FlashSaleItemId,
                i.ComboOfferId)).ToList();
        }
        else
        {
            return ([], new Dictionary<int, Product>());
        }

        if (lines.Count == 0)
            return (lines, new Dictionary<int, Product>());

        var products = await LoadProductsForCartLinesAsync(lines, userId, guestCartId, ct);
        return (lines, products);
    }

    private async Task<Dictionary<int, Product>> LoadProductsForCartLinesAsync(
        List<CartLineSource> lines,
        string? userId,
        string? guestCartId,
        CancellationToken ct)
    {
        var productIds = lines.Select(l => l.ProductId).Distinct().ToList();
        var comboIds = lines
            .Where(l => l.ComboOfferId is > 0)
            .Select(l => l.ComboOfferId!.Value)
            .Distinct()
            .ToList();

        if (comboIds.Count > 0)
        {
            var comboProductIds = await _db.ComboOfferItems
                .AsNoTracking()
                .Where(i => comboIds.Contains(i.ComboOfferId) && !i.IsDeleted)
                .Select(i => i.ProductId)
                .Distinct()
                .ToListAsync(ct);

            productIds = productIds.Concat(comboProductIds).Distinct().ToList();
        }

        if (productIds.Count == 0)
            return new Dictionary<int, Product>();

        var products = await _db.Products
            .AsNoTracking()
            .Include(p => p.Images.Where(i => i.ImageInfo == null))
            .Include(p => p.Variants.Where(v => !v.IsDeleted))
            .Where(p => productIds.Contains(p.Id) && !p.IsDeleted)
            .ToDictionaryAsync(p => p.Id, ct);
        OwnStockHolds.AddTo(products.Values, await _ownHolds.LoadAsync(userId, guestCartId, ct));
        return products;
    }

    private async Task<CartResponse> GetUserCartAsync(string userId, CancellationToken ct)
    {
        await RepairStoredCartVariantsAsync(userId, ct);
        var (lines, products) = await LoadCartSourcesAsync(userId, null, ct);
        return await BuildCartResponseAsync(lines, products, userId, null, ct);
    }

    private async Task<CartResponse> GetGuestCartAsync(string? guestCartId, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(guestCartId))
            return EmptyCart();

        var (lines, products) = await LoadCartSourcesAsync(null, guestCartId, ct);
        return await BuildCartResponseAsync(lines, products, null, guestCartId, ct);
    }

    private async Task<CartResponse> BuildGuestResponseAsync(
        string guestCartId,
        GuestCart guest,
        CancellationToken ct)
    {
        var lines = guest.Items.Select(i => new CartLineSource(
            i.LineId.ToString(),
            i.ProductId,
            i.ProductVariantId,
            i.Quantity,
            i.FlashSalePrice,
            i.FlashSaleItemId,
            i.ComboOfferId)).ToList();

        if (lines.Count == 0)
            return EmptyCart();

        var products = await LoadProductsForCartLinesAsync(lines, null, guestCartId, ct);
        return await BuildCartResponseAsync(lines, products, null, guestCartId, ct);
    }

    private async Task<Dictionary<int, ComboOffer>> LoadCombosForLinesAsync(
        List<CartLineSource> lineList,
        CancellationToken ct)
    {
        var comboIds = lineList
            .Where(l => l.ComboOfferId is > 0)
            .Select(l => l.ComboOfferId!.Value)
            .Distinct()
            .ToList();

        if (comboIds.Count == 0)
            return new Dictionary<int, ComboOffer>();

        return await _db.ComboOffers
            .AsNoTracking()
            .Include(c => c.Items.Where(i => !i.IsDeleted))
            .Where(c => comboIds.Contains(c.Id) && !c.IsDeleted)
            .ToDictionaryAsync(c => c.Id, ct);
    }

    private async Task<CartResponse> BuildCartResponseAsync(
        List<CartLineSource> lineList,
        Dictionary<int, Product> products,
        string? userId,
        string? guestCartId,
        CancellationToken ct)
    {
        if (lineList.Count == 0)
            return EmptyCart();

        var priced = await PriceLinesAsync(lineList, products, userId, guestCartId, ct);
        var items = priced.Items;
        var subtotal = items.Sum(i => i.LineTotal);
        var response = new CartResponse
        {
            Items = items,
            ItemCount = items.Sum(i => i.Quantity),
            Subtotal = subtotal,
            Discount = 0,
            Total = subtotal,
            FreeDelivery = BuildFreeDelivery(items, subtotal, products, priced.Combos)
        };

        return await EnrichWithPromoAsync(response, priced.PromoLines, userId, guestCartId, ct);
    }

    /// <summary>
    /// The current price of every line that can still be bought. The promo code is worked out from
    /// these same lines, so it never counts something the customer does not pay for.
    /// </summary>
    private async Task<PricedLines> PriceLinesAsync(
        List<CartLineSource> lineList,
        Dictionary<int, Product> products,
        string? userId,
        string? guestCartId,
        CancellationToken ct)
    {
        var flashPrices = await FlashPrices.LoadAsync(
            _db,
            lineList.Where(l => l.ComboOfferId is not > 0).Select(l => l.ProductId).Distinct().ToList(),
            _clock.Now,
            () => _ownHolds.LoadAsync(userId, guestCartId, ct),
            ct);
        var flashUsed = new Dictionary<int, int>();
        var combos = await LoadCombosForLinesAsync(lineList, ct);
        var now = _clock.Now;

        var items = new List<CartItemDto>();
        var promoLines = new List<PromoCartLine>();
        foreach (var line in lineList)
        {
            if (line.ComboOfferId is > 0)
            {
                if (!combos.TryGetValue(line.ComboOfferId.Value, out var combo)
                    || !combo.IsActive || combo.StartDate > now || combo.EndDate < now)
                {
                    continue;
                }

                var comboMaxQty = ComboOfferService.CalculateMaxQuantity(combo, products);
                var comboInStock = ComboOfferService.IsInStock(combo, products);
                var comboUnitPrice = (double)combo.ComboPrice;
                var comboImage = string.IsNullOrWhiteSpace(combo.ImageUrl)
                    ? products.TryGetValue(line.ProductId, out var displayProduct)
                        ? displayProduct.Images.OrderBy(img => img.DisplayOrder).FirstOrDefault()?.ImageUrl
                            ?? displayProduct.ImageUrl
                        : string.Empty
                    : combo.ImageUrl;

                items.Add(new CartItemDto
                {
                    LineId = line.LineId,
                    ProductId = line.ProductId,
                    ProductVariantId = line.VariantId,
                    ComboOfferId = combo.Id,
                    Title = combo.Name,
                    TitleAr = combo.NameAr,
                    Slug = combo.Id.ToString(),
                    ImageUrl = comboImage,
                    Quantity = line.Qty,
                    UnitPrice = comboUnitPrice,
                    LineTotal = comboUnitPrice * line.Qty,
                    InStock = comboInStock && line.Qty <= comboMaxQty,
                    MaxQuantity = comboMaxQty
                });

                var comboListPrice = ComboOfferService.CalculateOriginalPrice(combo, products);
                promoLines.Add(new PromoCartLine
                {
                    ProductId = line.ProductId,
                    ProductVariantId = line.VariantId,
                    ComboOfferId = combo.Id,
                    UnitPrice = comboUnitPrice,
                    Quantity = line.Qty,
                    ListPrice = comboListPrice,
                    ProductListPrice = comboListPrice
                });
                continue;
            }

            if (!products.TryGetValue(line.ProductId, out var product))
                continue;

            var variantId = line.VariantId;
            if (product.ProductType == ProductType.Variable && variantId is not > 0)
            {
                var resolvedVariantId = ResolveDefaultVariantId(product);
                if (resolvedVariantId is > 0)
                {
                    variantId = resolvedVariantId;
                    await PersistCartVariantAsync(line, resolvedVariantId.Value, userId, guestCartId, ct);
                }
            }

            var (unitPrice, inStock, maxQty) = ResolveLinePricing(product, variantId);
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
                    unitPrice = (double)flash.Price;
                    maxQty = Math.Min(maxQty, left);
                }
            }

            // Remembered, so the customer can be told if this price goes up later.
            if (flash is not null && (line.FlashPrice is null || line.FlashPrice > flash.Price))
                await PersistFlashPriceAsync(line, flash, userId, guestCartId, ct);
            var previousPrice = line.FlashPrice is { } seen && (double)seen < unitPrice ? (double)seen : (double?)null;
            var image = product.Images.OrderBy(i => i.DisplayOrder).FirstOrDefault()?.ImageUrl ?? product.ImageUrl;

            items.Add(new CartItemDto
            {
                LineId = line.LineId,
                ProductId = line.ProductId,
                ProductVariantId = variantId,
                FlashSaleItemId = flash?.ItemId,
                Title = product.Title,
                TitleAr = product.TitleAr,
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
                ListPrice = chosen is null ? product.ListPrice : (double)chosen.Price,
                ProductListPrice = product.ListPrice
            });
        }

        return new PricedLines(items, promoLines, combos);
    }

    private sealed record PricedLines(
        List<CartItemDto> Items,
        List<PromoCartLine> PromoLines,
        Dictionary<int, ComboOffer> Combos);

    private async Task<PromoCustomer> PromoCustomerAsync(string? userId, string? guestCartId, CancellationToken ct) =>
        new(userId, OwnOrderIds: userId is null ? await _ownHolds.FindOrdersAsync(null, guestCartId, ct) : null);

    private async Task<CartResponse> EnrichWithPromoAsync(
        CartResponse cart,
        List<PromoCartLine> promoLines,
        string? userId,
        string? guestCartId,
        CancellationToken ct)
    {
        var key = GetPromoKey(userId, guestCartId);
        if (key is null || cart.Items.Count == 0)
            return cart;

        var stored = await _promos.GetAsync(key.Value.scope, key.Value.id, ct);
        if (stored is null)
            return cart;

        var validation = await _promoCodes.ValidateAndCalculateAsync(
            stored.Code, promoLines, await PromoCustomerAsync(userId, guestCartId, ct), ct);
        if (!validation.IsValid)
        {
            await _promos.RemoveAsync(key.Value.scope, key.Value.id, ct);
            return cart;
        }

        return new CartResponse
        {
            Items = cart.Items,
            ItemCount = cart.ItemCount,
            Subtotal = cart.Subtotal,
            Discount = validation.DiscountAmount,
            LineDiscounts = validation.LineDiscounts,
            Total = Math.Max(0, cart.Subtotal - validation.DiscountAmount),
            AppliedPromo = validation.Promo,
            FreeDelivery = cart.FreeDelivery
        };
    }

    /// <summary>
    /// Same rule as checkout (<see cref="DeliveryCalculator"/>): combo lines use the combo's
    /// settings, other lines their product's; the threshold applies to the pre-promo subtotal.
    /// The delivery charge itself depends on the city, so only progress is reported here.
    /// </summary>
    private static CartFreeDeliveryDto? BuildFreeDelivery(
        IReadOnlyList<CartItemDto> items,
        double subtotal,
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

    private async Task ClearStoredPromoAsync(string? userId, string? guestCartId, CancellationToken ct)
    {
        var key = GetPromoKey(userId, guestCartId);
        if (key is not null)
            await _promos.RemoveAsync(key.Value.scope, key.Value.id, ct);
    }

    private static (string scope, string id)? GetPromoKey(string? userId, string? guestCartId)
    {
        if (userId is not null)
            return ("user", userId);
        if (!string.IsNullOrEmpty(guestCartId))
            return ("guest", guestCartId);
        return null;
    }

    /// <param name="FlashPrice">The flash price the customer last saw on this line; never what is charged.</param>
    private sealed record CartLineSource(
        string LineId,
        int ProductId,
        int? VariantId,
        int Qty,
        decimal? FlashPrice,
        int? FlashSaleItemId,
        int? ComboOfferId);

    private async Task<Product?> LoadProductAsync(int productId, string? userId, string? guestCartId, CancellationToken ct)
    {
        // Not tracked: the customer's own held units are added to the counts below.
        var product = await _db.Products
            .AsNoTracking()
            .Include(p => p.Variants.Where(v => !v.IsDeleted))
            .FirstOrDefaultAsync(p => p.Id == productId && !p.IsDeleted, ct);
        if (product is not null)
            OwnStockHolds.AddTo([product], await _ownHolds.LoadAsync(userId, guestCartId, ct));
        return product;
    }

    private async Task<(ComboOffer Combo, ComboOfferItem FirstItem, int MaxQty)> ResolveComboOfferAsync(
        int comboOfferId,
        string? userId,
        string? guestCartId,
        CancellationToken ct)
    {
        var now = _clock.Now;
        var combo = await _db.ComboOffers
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
        var products = await _db.Products
            .AsNoTracking()
            .Include(p => p.Variants.Where(v => !v.IsDeleted))
            .Where(p => productIds.Contains(p.Id) && !p.IsDeleted)
            .ToDictionaryAsync(p => p.Id, ct);
        OwnStockHolds.AddTo(products.Values, await _ownHolds.LoadAsync(userId, guestCartId, ct));

        if (!ComboOfferService.IsInStock(combo, products))
            throw new InvalidOperationException("This combo is out of stock.");

        var maxQty = ComboOfferService.CalculateMaxQuantity(combo, products);
        if (maxQty <= 0)
            throw new InvalidOperationException("This combo is sold out.");

        return (combo, firstItem, maxQty);
    }

    private async Task EnsureFlashSaleRunsAsync(
        int flashSaleItemId,
        int productId,
        int? variantId,
        CancellationToken ct)
    {
        var item = await _db.FlashSaleItems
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

        var now = _clock.Now;
        if (now < sale.StartDate || now > sale.EndDate)
            throw new InvalidOperationException("This flash sale has ended.");

        if (item.FlashSaleQuantity <= 0)
            throw new InvalidOperationException("This flash sale item is sold out.");
    }

    /// <summary>
    /// Checks the new quantity of a line and returns the flash price it gets, or null for the normal
    /// price. A line cannot grow past what the sale has left; one that already was larger keeps the
    /// normal price.
    /// </summary>
    private async Task<FlashPrice?> CheckQuantityAsync(
        Product product,
        int? variantId,
        int quantity,
        int currentQuantity,
        string? userId,
        string? guestCartId,
        CancellationToken ct)
    {
        var (normalPrice, inStock, maxQty) = ResolveLinePricing(product, variantId);
        var flashPrices = await FlashPrices.LoadAsync(
            _db, [product.Id], _clock.Now, () => _ownHolds.LoadAsync(userId, guestCartId, ct), ct);
        var flash = flashPrices.Best(product.Id, variantId, normalPrice);

        if (inStock && flash is not null && flash.Left < maxQty && quantity > flash.Left && quantity > currentQuantity)
            throw new InvalidOperationException($"Only {flash.Left} item(s) available for this flash sale.");
        if (!inStock || quantity > maxQty)
            throw new InvalidOperationException($"Only {maxQty} item(s) available in stock.");

        return flash is not null && quantity <= flash.Left ? flash : null;
    }

    private async Task RepairStoredCartVariantsAsync(string userId, CancellationToken ct)
    {
        var lines = await _db.ShoppingCartLines
            .Where(c => c.ApplicationUserId == userId && c.ProductVariantId == null && c.ComboOfferId == null)
            .ToListAsync(ct);

        if (lines.Count == 0)
            return;

        var productIds = lines.Select(l => l.ProductId).Distinct().ToList();
        var products = await _db.Products
            .Include(p => p.Variants.Where(v => !v.IsDeleted))
            .Where(p => productIds.Contains(p.Id) && !p.IsDeleted)
            .ToDictionaryAsync(p => p.Id, ct);

        var changed = false;
        foreach (var line in lines)
        {
            if (!products.TryGetValue(line.ProductId, out var product))
                continue;

            var variantId = ResolveVariantId(product, line.ProductVariantId);
            if (variantId is > 0 && line.ProductVariantId != variantId)
            {
                line.ProductVariantId = variantId;
                changed = true;
            }
        }

        if (changed)
            await _db.SaveChangesAsync(ct);
    }

    private static int? ResolveVariantId(Product product, int? requestedVariantId)
    {
        if (requestedVariantId is > 0)
            return requestedVariantId;

        return product.ProductType == ProductType.Variable
            ? ResolveDefaultVariantId(product)
            : null;
    }

    private static int? ResolveDefaultVariantId(Product product)
    {
        if (product.ProductType != ProductType.Variable)
            return null;

        var inStock = product.Variants
            .Where(v => !v.IsDeleted && v.StockQuantity > 0)
            .ToList();

        return inStock.Count == 0 ? null : inStock.MinBy(v => v.Price)!.Id;
    }

    private async Task PersistCartVariantAsync(
        CartLineSource line,
        int variantId,
        string? userId,
        string? guestCartId,
        CancellationToken ct)
    {
        if (userId is not null && int.TryParse(line.LineId, out var lineId))
        {
            var dbLine = await _db.ShoppingCartLines
                .FirstOrDefaultAsync(l => l.Id == lineId && l.ApplicationUserId == userId, ct);
            if (dbLine is not null && dbLine.ProductVariantId != variantId)
            {
                dbLine.ProductVariantId = variantId;
                await _db.SaveChangesAsync(ct);
            }

            return;
        }

        if (!string.IsNullOrEmpty(guestCartId) && Guid.TryParse(line.LineId, out var guestLineId))
        {
            var guest = await _guestCarts.GetAsync(guestCartId, ct);
            var guestLine = guest.Items.FirstOrDefault(i => i.LineId == guestLineId);
            if (guestLine is not null && guestLine.ProductVariantId != variantId)
            {
                guestLine.ProductVariantId = variantId;
                await _guestCarts.SaveAsync(guestCartId, guest, ct);
            }
        }
    }

    private async Task PersistFlashPriceAsync(
        CartLineSource line,
        FlashPrice flash,
        string? userId,
        string? guestCartId,
        CancellationToken ct)
    {
        if (userId is not null && int.TryParse(line.LineId, out var lineId))
        {
            await _db.ShoppingCartLines
                .Where(l => l.Id == lineId && l.ApplicationUserId == userId)
                .ExecuteUpdateAsync(
                    s => s.SetProperty(l => l.FlashSaleItemId, flash.ItemId).SetProperty(l => l.FlashSalePrice, flash.Price),
                    ct);
            return;
        }

        if (!string.IsNullOrEmpty(guestCartId) && Guid.TryParse(line.LineId, out var guestLineId))
        {
            var guest = await _guestCarts.GetAsync(guestCartId, ct);
            if (guest.Items.FirstOrDefault(i => i.LineId == guestLineId) is { } guestLine)
            {
                guestLine.FlashSaleItemId = flash.ItemId;
                guestLine.FlashSalePrice = flash.Price;
                await _guestCarts.SaveAsync(guestCartId, guest, ct);
            }
        }
    }

    private static (double unitPrice, bool inStock, int maxQty) ResolveLinePricing(
        Product product,
        int? variantId)
    {
        if (variantId is > 0)
        {
            var variant = product.Variants.FirstOrDefault(v => v.Id == variantId && !v.IsDeleted);
            if (variant is null)
                return (product.Price, false, 0);

            return ((double)variant.Price, variant.StockQuantity > 0, Math.Max(variant.StockQuantity, 0));
        }

        if (product.ProductType == ProductType.Variable)
        {
            var inStock = product.Variants.Where(v => !v.IsDeleted && v.StockQuantity > 0).ToList();
            if (inStock.Count == 0)
                return (product.Price, false, 0);

            var cheapest = inStock.MinBy(v => v.Price)!;
            return ((double)cheapest.Price, true, inStock.Max(v => v.StockQuantity));
        }

        return (product.Price, product.StockQuantity > 0, Math.Max(product.StockQuantity, 0));
    }

    private static CartResponse EmptyCart() => new()
    {
        Items = Array.Empty<CartItemDto>(),
        ItemCount = 0,
        Subtotal = 0,
        Discount = 0,
        Total = 0
    };
}
