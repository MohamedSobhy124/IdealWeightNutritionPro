namespace IdealWeightNutrition.Contracts.Admin;

public sealed class AdminComboOfferListItemDto
{
    public required int Id { get; init; }
    public required string Name { get; init; }
    public required string NameAr { get; init; }
    public required string ImageUrl { get; init; }
    public required decimal ComboPrice { get; init; }
    public required decimal OriginalPrice { get; init; }
    /// <summary>What the contents cost today when bought one by one.</summary>
    public required decimal NormalPrice { get; init; }
    public required decimal SavingsPercent { get; init; }
    public required bool InStock { get; init; }
    public required DateTime StartDate { get; init; }
    public required DateTime EndDate { get; init; }
    public required bool IsActive { get; init; }
    public required bool IsDeleted { get; init; }
    /// <summary>"live", "scheduled", "ended" or "off", by the shop's clock (UAE time).</summary>
    public required string State { get; init; }
    public required int ItemCount { get; init; }
    public required int DisplayOrder { get; init; }
}

public sealed class AdminComboOfferItemDto
{
    public required int Id { get; init; }
    public required int ProductId { get; init; }
    public int? ProductVariantId { get; init; }
    public required string ProductTitle { get; init; }
    public string? ProductTitleAr { get; init; }
    /// <summary>"Flavour: Chocolate / Size: 2 kg" when the item is one variant of the product.</summary>
    public string? VariantName { get; init; }
    public string? VariantNameAr { get; init; }
    /// <summary>Today's price of one piece outside the combo; the cheapest variant's when none is named.</summary>
    public decimal? NormalPrice { get; init; }
    public string? ImageUrl { get; init; }
    public required int Quantity { get; init; }
    public required bool IsRequired { get; init; }
    public required int DisplayOrder { get; init; }
    public required bool IsDeleted { get; init; }
}

public sealed class AdminComboOfferDetailDto
{
    public required int Id { get; init; }
    public required string Name { get; init; }
    public required string NameAr { get; init; }
    public required string Description { get; init; }
    public required string DescriptionAr { get; init; }
    public required string ImageUrl { get; init; }
    public required decimal ComboPrice { get; init; }
    public required DateTime StartDate { get; init; }
    public required DateTime EndDate { get; init; }
    public required bool IsActive { get; init; }
    public required bool IsDeleted { get; init; }
    /// <summary>"live", "scheduled", "ended" or "off", by the shop's clock (UAE time).</summary>
    public required string State { get; init; }
    public required int MinimumQuantity { get; init; }
    public int? MaximumQuantity { get; init; }
    public required int DisplayOrder { get; init; }
    public bool AllowFreeDelivery { get; init; }
    public decimal FreeDeliveryMinimumAmount { get; init; }
    public required IReadOnlyList<AdminComboOfferItemDto> Items { get; init; }
    public IReadOnlyList<AdminComboOfferImageDto> Images { get; init; } = [];
}

public sealed class UpsertAdminComboOfferRequest
{
    public required string Name { get; init; }
    public required string NameAr { get; init; }
    public string Description { get; init; } = string.Empty;
    public string DescriptionAr { get; init; } = string.Empty;
    public string? ImageUrl { get; init; }
    public decimal ComboPrice { get; init; }
    public DateTime StartDate { get; init; }
    public DateTime EndDate { get; init; }
    public bool IsActive { get; init; } = true;
    public int MinimumQuantity { get; init; } = 1;
    public int? MaximumQuantity { get; init; }
    public int DisplayOrder { get; init; }
    public bool AllowFreeDelivery { get; init; }
    public decimal FreeDeliveryMinimumAmount { get; init; }
}

public sealed class AddAdminComboOfferItemRequest
{
    public int ProductId { get; init; }
    public int? ProductVariantId { get; init; }
    public int Quantity { get; init; } = 1;
    public bool IsRequired { get; init; } = true;
}

public sealed class AdminComboOfferImageDto
{
    public required int Id { get; init; }
    public required string ImageUrl { get; init; }
    public required int DisplayOrder { get; init; }
    public string? ImageInfo { get; init; }
}

public sealed class UpdateAdminComboOfferItemRequest
{
    public int Quantity { get; init; } = 1;
    public int DisplayOrder { get; init; }
    public bool IsRequired { get; init; } = true;
}
