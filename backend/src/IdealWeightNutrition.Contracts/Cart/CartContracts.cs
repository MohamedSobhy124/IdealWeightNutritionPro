using System.Text.Json.Serialization;

namespace IdealWeightNutrition.Contracts.Cart;

public sealed class CartItemDto
{
    public required string LineId { get; init; }
    public required int ProductId { get; init; }
    public int? ProductVariantId { get; init; }
    public required string Title { get; init; }
    public string TitleAr { get; init; } = string.Empty;
    /// <summary>"Flavour: Chocolate / Size: 2 kg" for the chosen option. Null without options and for a combo.</summary>
    public string? VariantName { get; init; }
    public string? VariantNameAr { get; init; }
    public required string Slug { get; init; }
    public required string ImageUrl { get; init; }
    public required int Quantity { get; init; }
    public required decimal UnitPrice { get; init; }
    /// <summary>
    /// The lower price this line had when it was added, when the price has gone up since then (its
    /// flash sale ended or was changed). Null otherwise.
    /// </summary>
    public decimal? PreviousUnitPrice { get; init; }
    public required decimal LineTotal { get; init; }
    public required bool InStock { get; init; }
    public int MaxQuantity { get; init; }
    public int? FlashSaleItemId { get; init; }
    public int? ComboOfferId { get; init; }
}

public sealed class CartResponse
{
    public required IReadOnlyList<CartItemDto> Items { get; init; }
    public required int ItemCount { get; init; }
    public required decimal Subtotal { get; init; }
    public decimal Discount { get; init; }
    /// <summary>For checkout only: the part of the discount on each of <see cref="Items"/>. Empty without a promo code.</summary>
    [JsonIgnore]
    public IReadOnlyList<decimal> LineDiscounts { get; init; } = [];
    public decimal Total { get; init; }
    public CartPromoDto? AppliedPromo { get; init; }
    /// <summary>Free-delivery progress for the cart, independent of the delivery city.</summary>
    public CartFreeDeliveryDto? FreeDelivery { get; init; }
}

public sealed class CartFreeDeliveryDto
{
    /// <summary>Every item allows free delivery, so a threshold applies.</summary>
    public required bool Available { get; init; }
    /// <summary>Subtotal (before promo discount) needed; null when not available.</summary>
    public decimal? Threshold { get; init; }
    /// <summary>The subtotal has reached the threshold.</summary>
    public required bool Qualifies { get; init; }
    /// <summary>How much more subtotal is needed; 0 when it qualifies or is not available.</summary>
    public required decimal AmountRemaining { get; init; }
}

public sealed class AddCartItemRequest
{
    public int ProductId { get; init; }
    public int Quantity { get; init; } = 1;
    public int? ProductVariantId { get; init; }
    public int? FlashSaleItemId { get; init; }
    public int? ComboOfferId { get; init; }
}

public sealed class UpdateCartItemRequest
{
    public int Quantity { get; init; }
}
