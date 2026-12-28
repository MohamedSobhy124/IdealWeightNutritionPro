namespace IdealWeightNutrition.Contracts.Cart;

public sealed class CartPromoDto
{
    public required int Id { get; init; }
    public required string Code { get; init; }
    public required string Description { get; init; }
    public required decimal DiscountAmount { get; init; }
}

public sealed class ApplyPromoRequest
{
    public required string Code { get; init; }
}

public sealed class PromoValidationResult
{
    public required bool IsValid { get; init; }
    public string? Message { get; init; }
    public CartPromoDto? Promo { get; init; }
    public decimal DiscountAmount { get; init; }
    /// <summary>The part of the discount on each line, in the order the lines were given. Empty for services.</summary>
    public IReadOnlyList<decimal> LineDiscounts { get; init; } = [];
}
