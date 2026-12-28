namespace IdealWeightNutrition.Contracts.Promotions;

public sealed class ComboOfferSummaryDto
{
    public required int Id { get; init; }
    public required string Name { get; init; }
    public string? NameAr { get; init; }
    public string? Description { get; init; }
    public string? DescriptionAr { get; init; }
    public required string ImageUrl { get; init; }
    public required decimal ComboPrice { get; init; }
    public required decimal OriginalPrice { get; init; }
    public required decimal SavingsPercent { get; init; }
    public required DateTime StartDate { get; init; }
    public required DateTime EndDate { get; init; }
    public required int ProductCount { get; init; }
    public required bool InStock { get; init; }
    public bool AllowFreeDelivery { get; init; }
    public decimal FreeDeliveryMinimumAmount { get; init; }
}

public sealed class ComboOfferLineItemDto
{
    public required int ProductId { get; init; }
    public int? ProductVariantId { get; init; }
    public required string Title { get; init; }
    /// <summary>The Arabic name, when the product has one.</summary>
    public string? TitleAr { get; init; }
    public required string Slug { get; init; }
    public required int Quantity { get; init; }
    public required bool IsRequired { get; init; }
    public required bool InStock { get; init; }
}

public sealed class ComboOfferDetailDto
{
    public required int Id { get; init; }
    public required string Name { get; init; }
    public string? NameAr { get; init; }
    public string? Description { get; init; }
    public string? DescriptionAr { get; init; }
    public required string ImageUrl { get; init; }
    public required decimal ComboPrice { get; init; }
    public required decimal OriginalPrice { get; init; }
    public required decimal SavingsPercent { get; init; }
    public required DateTime StartDate { get; init; }
    public required DateTime EndDate { get; init; }
    public required int MaxQuantity { get; init; }
    public required bool InStock { get; init; }
    public bool AllowFreeDelivery { get; init; }
    public decimal FreeDeliveryMinimumAmount { get; init; }
    public required IReadOnlyList<ComboOfferLineItemDto> Items { get; init; }
    public IReadOnlyList<ComboOfferImageDto> Images { get; init; } = [];
}

public sealed class ComboOfferImageDto
{
    public required string ImageUrl { get; init; }
    public string? ImageInfo { get; init; }
}
