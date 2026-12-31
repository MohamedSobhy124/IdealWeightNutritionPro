namespace IdealWeightNutrition.Contracts.Admin;

public sealed class AdminFlashSaleListItemDto
{
    public required int Id { get; init; }
    public required string Name { get; init; }
    public required string NameAr { get; init; }
    public required string ImageUrl { get; init; }
    public required DateTime StartDate { get; init; }
    public required DateTime EndDate { get; init; }
    public required bool IsActive { get; init; }
    public required bool IsDeleted { get; init; }
    /// <summary>"live", "scheduled", "ended" or "off", by the shop's clock (UAE time).</summary>
    public required string State { get; init; }
    public required int ItemCount { get; init; }
}

public sealed class AdminFlashSaleItemDto
{
    public required int Id { get; init; }
    public required int ProductId { get; init; }
    public int? ProductVariantId { get; init; }
    public required string ProductTitle { get; init; }
    public string? ProductTitleAr { get; init; }
    /// <summary>"Flavour: Chocolate / Size: 2 kg" when the item is one variant of the product.</summary>
    public string? VariantName { get; init; }
    public string? VariantNameAr { get; init; }
    /// <summary>Today's price outside the sale; the cheapest variant's when the item is a product with variants.</summary>
    public decimal? NormalPrice { get; init; }
    public string? ImageUrl { get; init; }
    public required decimal FlashSalePrice { get; init; }
    public required int FlashSaleQuantity { get; init; }
    public required int FlashSaleQuantityCreated { get; init; }
    public required DateTime AddedDate { get; init; }
    public required bool IsDeleted { get; init; }
}

public sealed class AdminFlashSaleDetailDto
{
    public required int Id { get; init; }
    public required string Name { get; init; }
    public required string NameAr { get; init; }
    public required string Description { get; init; }
    public required string DescriptionAr { get; init; }
    public required string ImageUrl { get; init; }
    public required DateTime StartDate { get; init; }
    public required DateTime EndDate { get; init; }
    public required bool IsActive { get; init; }
    public required bool IsDeleted { get; init; }
    /// <summary>"live", "scheduled", "ended" or "off", by the shop's clock (UAE time).</summary>
    public required string State { get; init; }
    public required DateTime CreatedDate { get; init; }
    public required IReadOnlyList<AdminFlashSaleItemDto> Items { get; init; }
}

public sealed class UpsertAdminFlashSaleRequest
{
    public required string Name { get; init; }
    public required string NameAr { get; init; }
    public string Description { get; init; } = string.Empty;
    public string DescriptionAr { get; init; } = string.Empty;
    public string? ImageUrl { get; init; }
    public DateTime StartDate { get; init; }
    public DateTime EndDate { get; init; }
    public bool IsActive { get; init; } = true;
}

/// <summary>
/// Only what staff changed: the quantity falls with every order, so an old one must not come back
/// when just the price is saved.
/// </summary>
public sealed class UpdateAdminFlashSaleItemRequest
{
    public decimal? FlashSalePrice { get; init; }
    public int? FlashSaleQuantity { get; init; }
}

public sealed class AddAdminFlashSaleItemRequest
{
    public int ProductId { get; init; }
    public int? ProductVariantId { get; init; }
    public decimal FlashSalePrice { get; init; }
    public int FlashSaleQuantity { get; init; }
}
