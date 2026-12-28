namespace IdealWeightNutrition.Contracts.Admin;

public sealed class AdminProductImageDto
{
    public required int Id { get; init; }
    public required string ImageUrl { get; init; }
    public required int DisplayOrder { get; init; }
    public string? ImageInfo { get; init; }
}

public sealed class UpdateProductInfoImageRequest
{
    public string? ImageInfo { get; init; }
}

public sealed class AdminProductListItemDto
{
    public required int Id { get; init; }
    public required string Title { get; init; }
    public string? TitleAr { get; init; }
    public required string Slug { get; init; }
    public required string ImageUrl { get; init; }
    public required decimal Price { get; init; }
    public required decimal ListPrice { get; init; }
    public required int StockQuantity { get; init; }
    public required string ProductType { get; init; }
    public string? CategoryName { get; init; }
    public string? CategoryNameAr { get; init; }
    public string? BrandName { get; init; }
    public string? BrandNameAr { get; init; }
    public required bool IsDeleted { get; init; }
    public DateTime? ExpiryDate { get; init; }
    public required bool InStock { get; init; }
    public required bool IsNew { get; init; }
    public required bool IsTrending { get; init; }
}

public sealed class AdminProductListResponse
{
    public required IReadOnlyList<AdminProductListItemDto> Items { get; init; }
    public required int TotalCount { get; init; }
    public required int Page { get; init; }
    public required int PageSize { get; init; }
}

public sealed class AdminProductVariantDto
{
    public required int Id { get; init; }
    public string? Sku { get; init; }
    public required string? VariantName { get; init; }
    public string? ImageUrl { get; init; }
    public required decimal Price { get; init; }
    public decimal? ListPrice { get; init; }
    public required int StockQuantity { get; init; }
    public required int MinimumStockAlert { get; init; }
    public DateTime? ExpiryDate { get; init; }
    public required bool IsDeleted { get; init; }
}

public sealed class AdminProductDetailDto
{
    public required int Id { get; init; }
    public required string Title { get; init; }
    public string TitleAr { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public string DescriptionAr { get; init; } = string.Empty;
    public string? SuggestedUse { get; init; }
    public string? SuggestedUseAr { get; init; }
    public string? HealthNotes { get; init; }
    public string? HealthNotesAr { get; init; }
    public string? Specification { get; init; }
    public string? SpecificationAr { get; init; }
    public required string Slug { get; init; }
    /// <summary>The stored slug (null when none was ever set; Slug then falls back to the id).</summary>
    public string? SlugEn { get; init; }
    public required string ImageUrl { get; init; }
    public required decimal Price { get; init; }
    public required decimal ListPrice { get; init; }
    public decimal? StoreCost { get; init; }
    public required int StockQuantity { get; init; }
    public required int MinimumStockAlert { get; init; }
    public required bool IsNew { get; init; }
    public required bool IsTrending { get; init; }
    public required bool AllowFreeDelivery { get; init; }
    public required decimal FreeDeliveryMinimumAmount { get; init; }
    public required string ProductType { get; init; }
    public int CategoryId { get; init; }
    public int? BrandId { get; init; }
    public string? CategoryName { get; init; }
    public string? CategoryNameAr { get; init; }
    public string? BrandName { get; init; }
    public string? BrandNameAr { get; init; }
    public required bool IsDeleted { get; init; }
    public DateTime? ExpiryDate { get; init; }
    public required IReadOnlyList<AdminProductVariantDto> Variants { get; init; }
    public required IReadOnlyList<AdminProductImageDto> Images { get; init; }
    public required IReadOnlyList<AdminProductOptionDto> Options { get; init; }
}

public sealed class UpdateAdminProductVariantRequest
{
    public int Id { get; init; }
    public decimal Price { get; init; }
    /// <summary>Sent only when staff changed it; null keeps the current stock.</summary>
    public int? StockQuantity { get; init; }
    /// <summary>The stock the editor showed. The save is refused when it is no longer the current one.</summary>
    public int? ExpectedStockQuantity { get; init; }
    public decimal? ListPrice { get; init; }
    public int MinimumStockAlert { get; init; } = 5;
    public string? Sku { get; init; }
    public DateTime? ExpiryDate { get; init; }
}

public sealed class UpdateAdminProductRequest
{
    public required string Title { get; init; }
    // Optional: null leaves the stored value unchanged (keeps older callers working).
    public string? TitleAr { get; init; }
    public string? Description { get; init; }
    public string? DescriptionAr { get; init; }
    public string? SuggestedUse { get; init; }
    public string? SuggestedUseAr { get; init; }
    public string? HealthNotes { get; init; }
    public string? HealthNotesAr { get; init; }
    public string? Specification { get; init; }
    public string? SpecificationAr { get; init; }
    public string? Slug { get; init; }
    public int? CategoryId { get; init; }
    /// <summary>Applied only when CategoryId is sent; null or 0 clears the brand.</summary>
    public int? BrandId { get; init; }
    public decimal Price { get; init; }
    public decimal ListPrice { get; init; }
    public decimal? StoreCost { get; init; }
    /// <summary>Sent only when staff changed it; null keeps the current stock.</summary>
    public int? StockQuantity { get; init; }
    /// <summary>The stock the editor showed. The save is refused when it is no longer the current one.</summary>
    public int? ExpectedStockQuantity { get; init; }
    public int MinimumStockAlert { get; init; } = 5;
    public bool IsNew { get; init; }
    public bool IsTrending { get; init; }
    public bool AllowFreeDelivery { get; init; }
    public decimal FreeDeliveryMinimumAmount { get; init; }
    public bool IsDeleted { get; init; }
    public DateTime? ExpiryDate { get; init; }
    public IReadOnlyList<UpdateAdminProductVariantRequest>? Variants { get; init; }
}

public sealed class CreateAdminProductRequest
{
    public required string Title { get; init; }
    public string? TitleAr { get; init; }
    public string? Description { get; init; }
    public string? DescriptionAr { get; init; }
    public string? SuggestedUse { get; init; }
    public string? SuggestedUseAr { get; init; }
    public string? HealthNotes { get; init; }
    public string? HealthNotesAr { get; init; }
    public string? Specification { get; init; }
    public string? SpecificationAr { get; init; }
    /// <summary>"Simple" (default) or "Variable".</summary>
    public string? ProductType { get; init; }
    public string? Slug { get; init; }
    public required int CategoryId { get; init; }
    public int? BrandId { get; init; }
    public decimal Price { get; init; }
    public decimal ListPrice { get; init; }
    public decimal? StoreCost { get; init; }
    public int StockQuantity { get; init; }
    public int MinimumStockAlert { get; init; } = 5;
    public bool IsNew { get; init; }
    public bool IsTrending { get; init; }
    public bool AllowFreeDelivery { get; init; }
    public decimal FreeDeliveryMinimumAmount { get; init; }
    public DateTime? ExpiryDate { get; init; }
}

public sealed class RegenerateProductSlugsResponse
{
    public required bool Success { get; init; }
    public required string Message { get; init; }
    public int UpdatedCount { get; init; }
    public int TotalProducts { get; init; }
}

public sealed class AdminProductStatisticsDto
{
    public required int Total { get; init; }
    public required int Active { get; init; }
    public required int LowStock { get; init; }
    public required int OutOfStock { get; init; }
    public required int Deleted { get; init; }
    public required int Expiring { get; init; }
}
