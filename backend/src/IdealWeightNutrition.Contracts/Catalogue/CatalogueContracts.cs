using IdealWeightNutrition.Contracts.Common;

namespace IdealWeightNutrition.Contracts.Catalogue;

public sealed class ProductListResponse : PagedResult<ProductListItemDto>
{
    /// <summary>No product has every searched word; these have at least one of them, best first.</summary>
    public bool ClosestMatches { get; init; }
}

public sealed class ProductListItemDto
{
    public required int Id { get; init; }
    public required string Slug { get; init; }
    public required string Title { get; init; }
    public required string TitleAr { get; init; }
    public required decimal Price { get; init; }
    public required decimal ListPrice { get; init; }
    public required bool InStock { get; init; }
    public required string ImageUrl { get; init; }
    public int? CategoryId { get; init; }
    public string? CategoryName { get; init; }
    public int? BrandId { get; init; }
    public string? BrandName { get; init; }
    /// <summary>The Arabic brand name, when the brand has one.</summary>
    public string? BrandNameAr { get; init; }
    public bool IsNew { get; init; }
    public bool IsTrending { get; init; }
    public int? DisplayVariantId { get; init; }
    public required string ProductType { get; init; }
    /// <summary>Average of approved reviews (0 when there are none).</summary>
    public double AverageRating { get; init; }
    /// <summary>Number of approved reviews.</summary>
    public int ReviewCount { get; init; }
    /// <summary>Units in stock for the displayed item (display variant, or the simple product).</summary>
    public int StockQuantity { get; init; }
    /// <summary>Second gallery image, for a hover swap on product cards.</summary>
    public string? SecondImageUrl { get; init; }
    /// <summary>First choice the shopper makes (e.g. flavour), for chips on product cards; null for simple products.</summary>
    public ProductOptionPreviewDto? OptionPreview { get; init; }
}

/// <summary>A product's first option with up to four of its values, plus how many values it has in total.</summary>
public sealed class ProductOptionPreviewDto
{
    public string Name { get; init; } = string.Empty;
    public string NameAr { get; init; } = string.Empty;
    public IReadOnlyList<ProductOptionPreviewValueDto> Values { get; init; } = [];
    public int TotalValues { get; init; }
}

public sealed class ProductOptionPreviewValueDto
{
    public string Value { get; init; } = string.Empty;
    public string ValueAr { get; init; } = string.Empty;
}

public sealed class ProductDetailDto
{
    public required int Id { get; init; }
    public required string Slug { get; init; }
    public required string Title { get; init; }
    public required string TitleAr { get; init; }
    public required string Description { get; init; }
    public required string DescriptionAr { get; init; }
    public string? SuggestedUse { get; init; }
    public string? SuggestedUseAr { get; init; }
    public string? HealthNotes { get; init; }
    public string? HealthNotesAr { get; init; }
    public string? Specification { get; init; }
    public string? SpecificationAr { get; init; }
    public required decimal Price { get; init; }
    public required decimal ListPrice { get; init; }
    public required bool InStock { get; init; }
    public required int StockQuantity { get; init; }
    public required string ProductType { get; init; }
    public required IReadOnlyList<string> ImageUrls { get; init; }
    /// <summary>Pictures of the nutrition facts, apart from the product photos.</summary>
    public IReadOnlyList<string> InfoImageUrls { get; init; } = [];
    public CategoryDto? Category { get; init; }
    public BrandDto? Brand { get; init; }
    public bool IsNew { get; init; }
    public bool IsTrending { get; init; }
    public bool AllowFreeDelivery { get; init; }
    public decimal FreeDeliveryMinimumAmount { get; init; }
    public IReadOnlyList<StorefrontProductOptionDto> Options { get; init; } = [];
    public IReadOnlyList<StorefrontProductVariantDto> Variants { get; init; } = [];
}

public sealed class StorefrontProductOptionDto
{
    public required int Id { get; init; }
    public required string Name { get; init; }
    public required string NameAr { get; init; }
    public required IReadOnlyList<StorefrontProductOptionValueDto> Values { get; init; }
}

public sealed class StorefrontProductOptionValueDto
{
    public required int Id { get; init; }
    public required string Value { get; init; }
    public required string ValueAr { get; init; }
}

public sealed class StorefrontProductVariantDto
{
    public required int Id { get; init; }
    public string? Sku { get; init; }
    public required decimal Price { get; init; }
    public decimal? ListPrice { get; init; }
    public required int StockQuantity { get; init; }
    public string? ImageUrl { get; init; }
    public required IReadOnlyList<int> OptionValueIds { get; init; }
}

public sealed class CategoryDto
{
    public required int Id { get; init; }
    public required string Name { get; init; }
    public required string NameAr { get; init; }
    public string? ImageUrl { get; init; }
}

public sealed class BrandDto
{
    public required int Id { get; init; }
    public required string Name { get; init; }
    public required string NameAr { get; init; }
    public string? ImageUrl { get; init; }
}

public sealed class ProductQueryRequest
{
    public string? Search { get; init; }
    public int? CategoryId { get; init; }
    public int? BrandId { get; init; }
    public string? Availability { get; init; }
    /// <summary>Inclusive lower bound on the displayed price (AED). Optional.</summary>
    public decimal? MinPrice { get; init; }
    /// <summary>Inclusive upper bound on the displayed price (AED). Optional.</summary>
    public decimal? MaxPrice { get; init; }
    public string? SortBy { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 20;
}

public sealed class CategoryProductSectionDto
{
    public required CategoryDto Category { get; init; }
    public required IReadOnlyList<ProductListItemDto> Products { get; init; }
}
