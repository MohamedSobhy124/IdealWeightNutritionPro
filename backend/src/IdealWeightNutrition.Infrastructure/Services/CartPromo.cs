using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Contracts.Cart;

namespace IdealWeightNutrition.Infrastructure.Services;

/// <summary>The promo code a customer entered. It is kept beside the cart for as long as it applies.</summary>
internal sealed class CartPromo(AppliedPromoStore applied, IPromoCodeService promoCodes, OwnStockHolds ownHolds)
{
    /// <summary>Remembers the code, or says why it does not apply to these lines.</summary>
    public async Task ApplyAsync(
        string code, List<PromoCartLine> lines, string? userId, string? guestCartId, CancellationToken ct)
    {
        var validation = await promoCodes.ValidateAndCalculateAsync(code, lines, await CustomerAsync(userId, guestCartId, ct), ct);
        if (!validation.IsValid)
            throw new InvalidOperationException(validation.Message ?? "Invalid promo code.");

        var key = KeyOf(userId, guestCartId) ?? throw new InvalidOperationException("Cart not found.");
        await applied.SaveAsync(
            key.Scope,
            key.Id,
            new AppliedPromo { PromoCodeId = validation.Promo!.Id, Code = validation.Promo.Code },
            ct);
    }

    /// <summary>The cart with the discount of its code. A code that no longer applies is forgotten.</summary>
    public async Task<CartResponse> AddDiscountAsync(
        CartResponse cart, List<PromoCartLine> lines, string? userId, string? guestCartId, CancellationToken ct)
    {
        if (KeyOf(userId, guestCartId) is not { } key || cart.Items.Count == 0)
            return cart;

        var stored = await applied.GetAsync(key.Scope, key.Id, ct);
        if (stored is null)
            return cart;

        var validation = await promoCodes.ValidateAndCalculateAsync(
            stored.Code, lines, await CustomerAsync(userId, guestCartId, ct), ct);
        if (!validation.IsValid)
        {
            await applied.RemoveAsync(key.Scope, key.Id, ct);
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

    public async Task RemoveAsync(string? userId, string? guestCartId, CancellationToken ct)
    {
        if (KeyOf(userId, guestCartId) is { } key)
            await applied.RemoveAsync(key.Scope, key.Id, ct);
    }

    /// <summary>Someone who signs in keeps the code they entered as a guest.</summary>
    public async Task MoveToUserAsync(string userId, string guestCartId, CancellationToken ct)
    {
        var (from, to) = (KeyOf(null, guestCartId)!.Value, KeyOf(userId, null)!.Value);
        if (await applied.GetAsync(from.Scope, from.Id, ct) is not { } promo)
            return;

        await applied.SaveAsync(to.Scope, to.Id, promo, ct);
        await applied.RemoveAsync(from.Scope, from.Id, ct);
    }

    private async Task<PromoCustomer> CustomerAsync(string? userId, string? guestCartId, CancellationToken ct) =>
        new(userId, OwnOrderIds: userId is null ? await ownHolds.FindOrdersAsync(null, guestCartId, ct) : null);

    private static (string Scope, string Id)? KeyOf(string? userId, string? guestCartId)
    {
        if (userId is not null)
            return ("user", userId);
        if (!string.IsNullOrEmpty(guestCartId))
            return ("guest", guestCartId);
        return null;
    }
}
