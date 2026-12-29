using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Contracts.Cart;
using IdealWeightNutrition.Domain.Cart;
using IdealWeightNutrition.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace IdealWeightNutrition.Infrastructure.Services;

/// <summary>
/// Changes to a cart. <see cref="CartAvailability"/> says what can go in, <see cref="CartPricing"/> what it costs.
/// </summary>
internal sealed class CartService : ICartService
{
    private readonly AppDbContext _db;
    private readonly GuestCartStore _guestCarts;
    private readonly CartAvailability _availability;
    private readonly CartPricing _pricing;
    private readonly CartPromo _promo;

    public CartService(
        AppDbContext db,
        GuestCartStore guestCarts,
        CartAvailability availability,
        CartPricing pricing,
        CartPromo promo)
    {
        _db = db;
        _guestCarts = guestCarts;
        _availability = availability;
        _pricing = pricing;
        _promo = promo;
    }

    public async Task RememberOpenOrderAsync(string? guestCartId, int orderId, CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(guestCartId))
            return;

        using var turn = await GuestCartStore.LockAsync(guestCartId, ct);
        var guest = await _guestCarts.GetAsync(guestCartId, ct);
        guest.OpenOrderIds = guest.OpenOrderIds.Append(orderId).TakeLast(5).ToList();
        await _guestCarts.SaveAsync(guestCartId, guest, ct);
    }

    public string CreateGuestCartId() => Guid.NewGuid().ToString("N");

    public Task<CartResponse> GetCartAsync(string? userId, string? guestCartId, CancellationToken ct = default) =>
        _pricing.GetAsync(userId, guestCartId, ct);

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

        if (request.FlashSaleItemId is > 0)
            await _availability.EnsureFlashSaleRunsAsync(request.FlashSaleItemId.Value, request.ProductId, request.ProductVariantId, ct);

        var product = await _availability.LoadProductAsync(request.ProductId, userId, guestCartId, ct)
            ?? throw new InvalidOperationException("Product not found.");

        var variantId = CartAvailability.VariantOf(product, request.ProductVariantId);

        if (userId is not null)
        {
            await using var turn = await _db.LockCartAsync(userId, ct);
            var existing = await _db.ShoppingCartLines.FirstOrDefaultAsync(
                c => c.ApplicationUserId == userId
                    && c.ProductId == request.ProductId
                    && c.ProductVariantId == variantId
                    && c.ComboOfferId == null,
                ct);
            var quantity = Plus(existing?.Count, request.Quantity);
            var flash = await _availability.CheckQuantityAsync(product, variantId, quantity, currentQuantity: 0, userId, guestCartId, ct);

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
            await turn.CommitAsync(ct);
            return await _pricing.GetAsync(userId, null, ct);
        }

        guestCartId ??= CreateGuestCartId();
        GuestCart guest;
        using (await GuestCartStore.LockAsync(guestCartId, ct))
        {
            guest = await _guestCarts.GetAsync(guestCartId, ct);
            var line = guest.Items.FirstOrDefault(i =>
                i.ProductId == request.ProductId
                && i.ProductVariantId == variantId
                && i.ComboOfferId == null);
            var guestQuantity = Plus(line?.Quantity, request.Quantity);
            var guestFlash = await _availability.CheckQuantityAsync(product, variantId, guestQuantity, currentQuantity: 0, userId, guestCartId, ct);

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
        }

        return await _pricing.OfGuestAsync(guestCartId, guest, ct);
    }

    /// <summary>
    /// Stops at the largest number. A plain sum can go past it and turn negative, and a negative line
    /// would pay for the rest of the cart.
    /// </summary>
    private static int Plus(int? inCart, int more) => (int)Math.Min((long)(inCart ?? 0) + more, int.MaxValue);

    private async Task<CartResponse> AddComboItemAsync(
        string? userId,
        string? guestCartId,
        int comboOfferId,
        int quantity,
        CancellationToken ct)
    {
        if (userId is not null)
        {
            await using var turn = await _db.LockCartAsync(userId, ct);
            var existing = await _db.ShoppingCartLines.FirstOrDefaultAsync(
                c => c.ApplicationUserId == userId && c.ComboOfferId == comboOfferId,
                ct);
            await SetComboAsync(userId, guestCartId, existing, comboOfferId, quantity, ct);
            await _db.SaveChangesAsync(ct);
            await turn.CommitAsync(ct);
            return await _pricing.GetAsync(userId, null, ct);
        }

        guestCartId ??= CreateGuestCartId();
        GuestCart guest;
        using (await GuestCartStore.LockAsync(guestCartId, ct))
        {
            guest = await _guestCarts.GetAsync(guestCartId, ct);
            var line = guest.Items.FirstOrDefault(i => i.ComboOfferId == comboOfferId);
            var total = Plus(line?.Quantity, quantity);
            var firstItem = await _availability.CheckComboAsync(comboOfferId, total, null, guestCartId, ct);
            if (line is null)
            {
                line = new GuestCartLine
                {
                    LineId = Guid.NewGuid(),
                    ProductId = firstItem.ProductId,
                    ProductVariantId = firstItem.ProductVariantId,
                    ComboOfferId = comboOfferId
                };
                guest.Items.Add(line);
            }

            line.Quantity = total;
            await _guestCarts.SaveAsync(guestCartId, guest, ct);
        }

        return await _pricing.OfGuestAsync(guestCartId, guest, ct);
    }

    /// <summary>Adds to the customer's line of this combo, or starts one.</summary>
    private async Task SetComboAsync(
        string userId, string? guestCartId, ShoppingCartLine? line, int comboOfferId, int more, CancellationToken ct)
    {
        var total = Plus(line?.Count, more);
        var firstItem = await _availability.CheckComboAsync(comboOfferId, total, userId, guestCartId, ct);
        if (line is null)
        {
            line = new ShoppingCartLine
            {
                ProductId = firstItem.ProductId,
                ProductVariantId = firstItem.ProductVariantId,
                ApplicationUserId = userId,
                ComboOfferId = comboOfferId
            };
            _db.ShoppingCartLines.Add(line);
        }

        line.Count = total;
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
                    await _availability.CheckComboAsync(line.ComboOfferId.Value, request.Quantity, userId, null, ct);
                }
                else
                {
                    var product = await _availability.LoadProductAsync(line.ProductId, userId, null, ct)
                        ?? throw new InvalidOperationException("Product not found.");
                    var flash = await _availability.CheckQuantityAsync(
                        product, line.ProductVariantId, request.Quantity, line.Count, userId, null, ct);
                    line.FlashSaleItemId = flash?.ItemId;
                    line.FlashSalePrice = flash?.Price;
                }

                line.Count = request.Quantity;
            }

            await _db.SaveChangesAsync(ct);
            return await _pricing.GetAsync(userId, null, ct);
        }

        if (string.IsNullOrEmpty(guestCartId))
            throw new InvalidOperationException("Cart not found.");

        GuestCart guest;
        using (await GuestCartStore.LockAsync(guestCartId, ct))
        {
            guest = await _guestCarts.GetAsync(guestCartId, ct);
            var guestLine = guest.Items.FirstOrDefault(i => i.LineId.ToString() == lineId)
                ?? throw new InvalidOperationException("Cart item not found.");

            if (request.Quantity <= 0)
                guest.Items.Remove(guestLine);
            else
            {
                if (guestLine.ComboOfferId is > 0)
                {
                    await _availability.CheckComboAsync(guestLine.ComboOfferId.Value, request.Quantity, null, guestCartId, ct);
                }
                else
                {
                    var product = await _availability.LoadProductAsync(guestLine.ProductId, null, guestCartId, ct)
                        ?? throw new InvalidOperationException("Product not found.");
                    var flash = await _availability.CheckQuantityAsync(
                        product, guestLine.ProductVariantId, request.Quantity, guestLine.Quantity, null, guestCartId, ct);
                    guestLine.FlashSaleItemId = flash?.ItemId;
                    guestLine.FlashSalePrice = flash?.Price;
                }

                guestLine.Quantity = request.Quantity;
            }

            await _guestCarts.SaveAsync(guestCartId, guest, ct);
        }

        return await _pricing.OfGuestAsync(guestCartId, guest, ct);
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
            await _promo.RemoveAsync(userId, guestCartId, ct);
            return CartPricing.Empty;
        }

        if (!string.IsNullOrEmpty(guestCartId))
        {
            using var turn = await GuestCartStore.LockAsync(guestCartId, ct);
            await _guestCarts.RemoveAsync(guestCartId, ct);
            await _promo.RemoveAsync(userId, guestCartId, ct);
        }

        return CartPricing.Empty;
    }

    public async Task<CartResponse> ApplyPromoAsync(
        string? userId,
        string? guestCartId,
        ApplyPromoRequest request,
        CancellationToken ct = default)
    {
        var cart = await _pricing.LoadAsync(userId, guestCartId, ct);
        if (cart.Lines.Count == 0)
            throw new InvalidOperationException("Your cart is empty.");

        var priced = await _pricing.PriceAsync(cart, ct);
        await _promo.ApplyAsync(request.Code, priced.PromoLines, userId, guestCartId, ct);
        return await _pricing.BuildAsync(cart, ct);
    }

    public async Task<CartResponse> RemovePromoAsync(
        string? userId,
        string? guestCartId,
        CancellationToken ct = default)
    {
        await _promo.RemoveAsync(userId, guestCartId, ct);
        return await GetCartAsync(userId, guestCartId, ct);
    }

    public async Task<CartResponse> MergeGuestCartAsync(
        string userId,
        string? guestCartId,
        CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(guestCartId))
            return await _pricing.GetAsync(userId, null, ct);

        // Read in turn, so a second sign-in at the same moment finds the guest cart already moved.
        await using var turn = await _db.LockCartAsync(userId, ct);
        using var guestTurn = await GuestCartStore.LockAsync(guestCartId, ct);
        var guest = await _guestCarts.GetAsync(guestCartId, ct);
        if (guest.Items.Count == 0)
        {
            await _guestCarts.RemoveAsync(guestCartId, ct);
            await turn.CommitAsync(ct);
            return await _pricing.GetAsync(userId, null, ct);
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
                    var comboLine = userLines.FirstOrDefault(l => l.ComboOfferId == guestItem.ComboOfferId);
                    await SetComboAsync(userId, guestCartId, comboLine, guestItem.ComboOfferId.Value, guestItem.Quantity, ct);
                }
                catch (InvalidOperationException)
                {
                    // Over or sold out by now: it stays out of the cart.
                }

                continue;
            }

            var exists = userLines.Any(l =>
                l.ProductId == guestItem.ProductId
                && l.ProductVariantId == guestItem.ProductVariantId
                && l.ComboOfferId == null);

            if (exists)
                continue;

            var product = await _availability.LoadProductAsync(guestItem.ProductId, userId, guestCartId, ct);
            if (product is null)
                continue;

            var variantId = CartAvailability.VariantOf(product, guestItem.ProductVariantId);

            try
            {
                await _availability.CheckQuantityAsync(product, variantId, guestItem.Quantity, guestItem.Quantity, userId, guestCartId, ct);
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

        await _promo.MoveToUserAsync(userId, guestCartId, ct);
        await _guestCarts.RemoveAsync(guestCartId, ct);
        await turn.CommitAsync(ct);
        return await _pricing.GetAsync(userId, null, ct);
    }
}
