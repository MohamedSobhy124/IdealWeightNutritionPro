using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Contracts.Catalogue;
using IdealWeightNutrition.Contracts.Common;
using IdealWeightNutrition.Domain.Catalogue;
using IdealWeightNutrition.Domain.Constants;
using IdealWeightNutrition.Infrastructure.Caching;
using IdealWeightNutrition.Infrastructure.Options;
using IdealWeightNutrition.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Options;

namespace IdealWeightNutrition.Infrastructure.Services;

internal sealed class CatalogueService : ICatalogueService
{
    /// <summary>Above every price; the price filter accepts nothing higher.</summary>
    private const decimal HighestPrice = 1_000_000_000m;

    internal const string CategoriesCacheKey = "catalogue:categories";
    internal const string BrandsCacheKey = "catalogue:brands";

    private readonly AppDbContext _db;
    private readonly IDistributedCache _cache;
    private readonly CacheOptions _cacheOptions;

    public CatalogueService(
        AppDbContext db,
        IDistributedCache cache,
        IOptions<CacheOptions> cacheOptions)
    {
        _db = db;
        _cache = cache;
        _cacheOptions = cacheOptions.Value;
    }

    public async Task<ProductListResponse> ListProductsAsync(
        ProductQueryRequest query,
        CancellationToken cancellationToken = default)
    {
        var page = Math.Max(1, query.Page);
        var pageSize = Math.Clamp(query.PageSize, 1, 100);

        var productsQuery = _db.Products
            .AsNoTracking()
            .Where(p => !p.IsDeleted);

        List<string>? closest = null;
        if (!string.IsNullOrWhiteSpace(query.Search))
            (productsQuery, closest) = await ProductSearch.ApplyAsync(productsQuery, query.Search, cancellationToken);

        if (query.CategoryId is > 0)
            productsQuery = productsQuery.Where(p => p.CategryId == query.CategoryId);

        if (query.BrandId is > 0)
            productsQuery = productsQuery.Where(p => p.BrandId == query.BrandId);

        if (!string.IsNullOrWhiteSpace(query.Availability))
        {
            productsQuery = query.Availability.ToLowerInvariant() switch
            {
                "instock" => productsQuery.Where(p =>
                    p.ProductType == ProductType.Simple
                        ? p.StockQuantity > 0
                        : p.Variants.Any(v => !v.IsDeleted && v.StockQuantity > 0)),
                "outofstock" => productsQuery.Where(p =>
                    p.ProductType == ProductType.Simple
                        ? p.StockQuantity == 0
                        : !p.Variants.Any(v => !v.IsDeleted && v.StockQuantity > 0)),
                _ => productsQuery
            };
        }

        // Price range on the price the storefront displays: the product price for
        // simple items, the cheapest in-stock variant for variable ones (same rule
        // as ResolveDisplayPricing, expressed so EF can translate it).
        if (query.MinPrice is > 0 || query.MaxPrice is > 0)
        {
            var min = Math.Clamp(query.MinPrice ?? 0, 0, HighestPrice);
            var max = query.MaxPrice is > 0 ? Math.Min(query.MaxPrice.Value, HighestPrice) : HighestPrice;
            productsQuery = productsQuery
                .Select(p => new
                {
                    Product = p,
                    DisplayPrice = p.ProductType == ProductType.Variable
                                   && p.Variants.Any(v => !v.IsDeleted && v.StockQuantity > 0)
                        ? p.Variants
                            .Where(v => !v.IsDeleted && v.StockQuantity > 0)
                            .Min(v => v.Price)
                        : p.Price
                })
                .Where(x => x.DisplayPrice >= min && x.DisplayPrice <= max)
                .Select(x => x.Product);
        }

        productsQuery = query.SortBy?.ToLowerInvariant() switch
        {
            "price_low" => productsQuery.OrderBy(DisplayPrice).ThenBy(p => p.Id),
            "price_high" => productsQuery.OrderByDescending(DisplayPrice).ThenBy(p => p.Id),
            "newest" => productsQuery.OrderByDescending(p => p.Id),
            "new" => productsQuery.OrderByDescending(p => p.IsNew).ThenByDescending(p => p.Id),
            "trending" => productsQuery.OrderByDescending(p => p.IsTrending).ThenByDescending(p => p.Id),
            "name" => productsQuery.OrderBy(p => p.Title).ThenBy(p => p.Id),
            // Close matches: the best ones first, unless the shopper chose an order.
            _ when closest is not null => ProductSearch.OrderByCloseness(productsQuery, closest)
                .ThenByDescending(p => p.IsTrending)
                .ThenBy(p => p.Id),
            _ => productsQuery
                .OrderByDescending(p => p.IsTrending)
                .ThenByDescending(p => p.IsNew)
                .ThenBy(p => p.Title)
                .ThenBy(p => p.Id)
        };

        var total = await productsQuery.CountAsync(cancellationToken);
        var items = await productsQuery
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(ListItemShape)
            .ToListAsync(cancellationToken);

        var ratings = await LoadRatingsAsync(items.Select(p => p.Id), cancellationToken);
        var optionPreviews = await LoadOptionPreviewsAsync(items, cancellationToken);

        return new ProductListResponse
        {
            ClosestMatches = closest is not null,
            Items = items.Select(p => MapListItem(p, ratings, optionPreviews)).ToList(),
            Page = page,
            PageSize = pageSize,
            TotalCount = total
        };
    }

    public async Task<ProductDetailDto?> GetProductBySlugAsync(
        string slug,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(slug))
            return null;

        var query = _db.Products
            .AsNoTracking()
            .Include(p => p.Category)
            .Include(p => p.Brand)
            .Include(p => p.Images.OrderBy(i => i.DisplayOrder))
            .Include(p => p.Variants.Where(v => !v.IsDeleted))
            .Where(p => !p.IsDeleted);

        Product? product = await query.FirstOrDefaultAsync(p => p.SlugEn == slug, cancellationToken);

        if (product is null && int.TryParse(slug, out var id))
            product = await query.FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

        if (product is null)
            return null;

        IReadOnlyList<StorefrontProductOptionDto> options = [];
        IReadOnlyList<StorefrontProductVariantDto> variants = [];

        if (product.ProductType == ProductType.Variable)
        {
            options = await _db.ProductOptions.AsNoTracking()
                .Where(o => o.ProductId == product.Id && !o.IsDeleted)
                .OrderBy(o => o.DisplayOrder)
                .Select(o => new StorefrontProductOptionDto
                {
                    Id = o.Id,
                    Name = o.Name,
                    NameAr = o.NameAr,
                    Values = o.OptionValues
                        .Where(v => !v.IsDeleted)
                        .OrderBy(v => v.DisplayOrder)
                        .Select(v => new StorefrontProductOptionValueDto
                        {
                            Id = v.Id,
                            Value = v.Value,
                            ValueAr = v.ValueAr
                        })
                        .ToList()
                })
                .ToListAsync(cancellationToken);

            var variantIds = product.Variants.Select(v => v.Id).ToList();
            var optionValueMap = await _db.ProductVariantOptionValues.AsNoTracking()
                .Where(vov => variantIds.Contains(vov.ProductVariantId))
                .GroupBy(vov => vov.ProductVariantId)
                .ToDictionaryAsync(
                    g => g.Key,
                    g => (IReadOnlyList<int>)g.Select(x => x.ProductOptionValueId).ToList(),
                    cancellationToken);

            variants = product.Variants
                .Where(v => !v.IsDeleted)
                .Select(v => new StorefrontProductVariantDto
                {
                    Id = v.Id,
                    Sku = v.Sku,
                    Price = v.Price,
                    ListPrice = v.ListPrice is null ? null : v.ListPrice,
                    StockQuantity = v.StockQuantity,
                    ImageUrl = v.ImageUrl,
                    OptionValueIds = optionValueMap.TryGetValue(v.Id, out var ids) ? ids : []
                })
                .ToList();
        }

        return MapDetail(product, options, variants);
    }

    public async Task<IReadOnlyList<CategoryDto>> ListCategoriesAsync(CancellationToken cancellationToken = default)
    {
        var ttl = TimeSpan.FromMinutes(_cacheOptions.ReferenceDataMinutes);
        if (ttl > TimeSpan.Zero)
        {
            var cached = await DistributedCacheJson.GetAsync<List<CategoryDto>>(
                _cache, CategoriesCacheKey, cancellationToken);
            if (cached is not null)
                return cached;
        }

        var categories = await _db.Categories
            .AsNoTracking()
            .Where(c => !c.IsDeleted)
            .OrderBy(c => c.Name)
            .Select(c => new CategoryDto
            {
                Id = c.Id,
                Name = c.Name,
                NameAr = c.NameAr,
                ImageUrl = c.ImageUrl
            })
            .ToListAsync(cancellationToken);

        if (ttl > TimeSpan.Zero)
        {
            await DistributedCacheJson.SetAsync(
                _cache, CategoriesCacheKey, categories, ttl, cancellationToken);
        }

        return categories;
    }

    public async Task<IReadOnlyList<BrandDto>> ListBrandsAsync(CancellationToken cancellationToken = default)
    {
        var ttl = TimeSpan.FromMinutes(_cacheOptions.ReferenceDataMinutes);
        if (ttl > TimeSpan.Zero)
        {
            var cached = await DistributedCacheJson.GetAsync<List<BrandDto>>(
                _cache, BrandsCacheKey, cancellationToken);
            if (cached is not null)
                return cached;
        }

        var brands = await _db.Brands
            .AsNoTracking()
            .Where(b => !b.IsDeleted)
            .OrderBy(b => b.Name)
            .Select(b => new BrandDto
            {
                Id = b.Id,
                Name = b.Name,
                NameAr = b.NameAr,
                ImageUrl = b.ImageUrl
            })
            .ToListAsync(cancellationToken);

        if (ttl > TimeSpan.Zero)
        {
            await DistributedCacheJson.SetAsync(
                _cache, BrandsCacheKey, brands, ttl, cancellationToken);
        }

        return brands;
    }

    public async Task<IReadOnlyList<ProductListItemDto>> ListDiscountedProductsAsync(
        int limit = 20,
        CancellationToken cancellationToken = default)
    {
        limit = Math.Clamp(limit, 1, 50);

        var mainDiscounts = await _db.Products
            .AsNoTracking()
            .Where(p => !p.IsDeleted
                && p.StockQuantity > 0
                && p.ListPrice > p.Price
                && p.ListPrice > 0)
            .OrderByDescending(p => (p.ListPrice - p.Price) / p.ListPrice)
            .Take(limit)
            .Select(ListItemShape)
            .ToListAsync(cancellationToken);

        var results = mainDiscounts
            .Select(p => (Product: p, Discount: (p.ListPrice - p.Price) / p.ListPrice))
            .ToList();

        if (results.Count < limit)
        {
            var existingIds = results.Select(r => r.Product.Id).ToHashSet();
            var variantCandidates = await _db.Products
                .AsNoTracking()
                .Where(p => !p.IsDeleted
                    && p.ProductType == ProductType.Variable
                    && p.StockQuantity > 0
                    && !existingIds.Contains(p.Id))
                .Take(50)
                .Select(ListItemShape)
                .ToListAsync(cancellationToken);

            foreach (var product in variantCandidates)
            {
                var maxDiscount = product.Variants
                    .Where(v => !v.IsDeleted
                        && v.StockQuantity > 0
                        && v.ListPrice is > 0
                        && v.ListPrice > v.Price)
                    .Select(v => (v.ListPrice!.Value - v.Price) / v.ListPrice.Value)
                    .DefaultIfEmpty(0)
                    .Max();

                if (maxDiscount > 0)
                    results.Add((product, maxDiscount));
            }

            results = results
                .OrderByDescending(r => r.Discount)
                .Take(limit)
                .ToList();
        }

        var ratings = await LoadRatingsAsync(results.Select(r => r.Product.Id), cancellationToken);
        var optionPreviews = await LoadOptionPreviewsAsync(results.Select(r => r.Product), cancellationToken);
        return results.Select(r => MapListItem(r.Product, ratings, optionPreviews)).ToList();
    }

    public async Task<IReadOnlyList<ProductListItemDto>> ListBoughtTogetherAsync(
        int productId,
        int limit = 3,
        CancellationToken cancellationToken = default)
    {
        limit = Math.Clamp(limit, 1, 8);
        string[] excludedStatuses = [OrderStatuses.Cancelled, OrderStatuses.Refunded, OrderStatuses.Returned];

        var ordersWithProduct = _db.OrderDetails
            .Where(d => d.ProductId == productId)
            .Select(d => d.OrderHeaderId);

        var ranked = await _db.OrderDetails
            .AsNoTracking()
            .Where(d => d.ProductId != productId && ordersWithProduct.Contains(d.OrderHeaderId))
            .Join(
                _db.OrderHeaders.Where(h => h.OrderStatus == null || !excludedStatuses.Contains(h.OrderStatus)),
                d => d.OrderHeaderId,
                h => h.Id,
                (d, h) => new { d.ProductId, d.OrderHeaderId })
            .Distinct()
            .GroupBy(x => x.ProductId)
            .Select(g => new { ProductId = g.Key, Orders = g.Count() })
            .OrderByDescending(x => x.Orders)
            .ThenBy(x => x.ProductId)
            .Take(limit * 3)
            .ToListAsync(cancellationToken);

        if (ranked.Count == 0)
            return [];

        var ids = ranked.Select(r => r.ProductId).ToList();
        var products = await _db.Products
            .AsNoTracking()
            .Where(p => ids.Contains(p.Id) && !p.IsDeleted)
            .Select(ListItemShape)
            .ToListAsync(cancellationToken);

        var ratings = await LoadRatingsAsync(products.Select(p => p.Id), cancellationToken);
        var optionPreviews = await LoadOptionPreviewsAsync(products, cancellationToken);
        var order = ranked.Select((r, i) => (r.ProductId, i)).ToDictionary(x => x.ProductId, x => x.i);

        return products
            .Select(p => MapListItem(p, ratings, optionPreviews))
            .Where(p => p.InStock)
            .OrderBy(p => order[p.Id])
            .Take(limit)
            .ToList();
    }

    public async Task<IReadOnlyList<CategoryProductSectionDto>> GetCategoryProductSectionsAsync(
        int maxCategories = 6,
        int productsPerCategory = 4,
        CancellationToken cancellationToken = default)
    {
        maxCategories = Math.Clamp(maxCategories, 1, 12);
        productsPerCategory = Math.Clamp(productsPerCategory, 1, 12);

        var categories = await _db.Categories
            .AsNoTracking()
            .Where(c => !c.IsDeleted)
            .OrderBy(c => c.Name)
            .Take(maxCategories)
            .ToListAsync(cancellationToken);

        if (categories.Count == 0)
            return [];

        var categoryIds = categories.Select(c => c.Id).ToList();

        // Newest in-stock products, top N per category, picked in SQL (CROSS APPLY) instead of
        // loading every in-stock product of these categories.
        var productIds = await _db.Categories
            .AsNoTracking()
            .Where(c => categoryIds.Contains(c.Id))
            .SelectMany(c => _db.Products
                .Where(p => !p.IsDeleted
                    && p.CategryId == c.Id
                    && (p.ProductType == ProductType.Simple
                        ? p.StockQuantity > 0
                        : p.Variants.Any(v => !v.IsDeleted && v.StockQuantity > 0)))
                .OrderByDescending(p => p.Id)
                .Take(productsPerCategory)
                .Select(p => p.Id))
            .ToListAsync(cancellationToken);

        var products = productIds.Count == 0
            ? []
            : await _db.Products
                .AsNoTracking()
                .Where(p => productIds.Contains(p.Id))
                .OrderByDescending(p => p.Id)
                .Select(ListItemShape)
                .ToListAsync(cancellationToken);

        var grouped = products
            .GroupBy(p => p.CategryId)
            .ToDictionary(g => g.Key, g => g.Take(productsPerCategory).ToList());

        var ratings = await LoadRatingsAsync(products.Select(p => p.Id), cancellationToken);
        var optionPreviews = await LoadOptionPreviewsAsync(products, cancellationToken);
        var sections = new List<CategoryProductSectionDto>();
        foreach (var category in categories)
        {
            if (!grouped.TryGetValue(category.Id, out var categoryProducts) || categoryProducts.Count == 0)
                continue;

            sections.Add(new CategoryProductSectionDto
            {
                Category = new CategoryDto
                {
                    Id = category.Id,
                    Name = category.Name,
                    NameAr = category.NameAr,
                    ImageUrl = category.ImageUrl
                },
                Products = categoryProducts.Select(p => MapListItem(p, ratings, optionPreviews)).ToList()
            });
        }

        return sections;
    }

    /// <summary>The price on the product card: same rule as <see cref="ResolveDisplayPricing"/>, for the database.</summary>
    private static readonly System.Linq.Expressions.Expression<Func<Product, decimal>> DisplayPrice = p =>
        p.ProductType == ProductType.Variable && p.Variants.Any(v => !v.IsDeleted && v.StockQuantity > 0)
            ? p.Variants.Where(v => !v.IsDeleted && v.StockQuantity > 0).Min(v => v.Price)
            : p.Price;

    /// <summary>
    /// Loads only what <see cref="MapListItem"/> reads: no long description/spec text columns,
    /// and only the names of the category and brand.
    /// </summary>
    private static readonly System.Linq.Expressions.Expression<Func<Product, Product>> ListItemShape = p => new Product
    {
        Id = p.Id,
        Title = p.Title,
        TitleAr = p.TitleAr,
        SlugEn = p.SlugEn,
        ListPrice = p.ListPrice,
        Price = p.Price,
        CategryId = p.CategryId,
        BrandId = p.BrandId,
        ImageUrl = p.ImageUrl,
        StockQuantity = p.StockQuantity,
        ProductType = p.ProductType,
        IsNew = p.IsNew,
        IsTrending = p.IsTrending,
        Category = p.Category == null ? null : new Category { Id = p.Category.Id, Name = p.Category.Name },
        Brand = p.Brand == null ? null : new Brand { Id = p.Brand.Id, Name = p.Brand.Name, NameAr = p.Brand.NameAr },
        Images = p.Images
            .Where(i => i.ImageInfo == null)
            .Select(i => new ProductImage { Id = i.Id, ImageUrl = i.ImageUrl, DisplayOrder = i.DisplayOrder })
            .ToList(),
        Variants = p.Variants
            .Where(v => !v.IsDeleted)
            // Stable order so equal-priced variants always resolve to the same display variant.
            .OrderBy(v => v.Id)
            .Select(v => new ProductVariant
            {
                Id = v.Id,
                Price = v.Price,
                ListPrice = v.ListPrice,
                StockQuantity = v.StockQuantity,
                IsDeleted = v.IsDeleted
            })
            .ToList()
    };

    /// <summary>
    /// First option (lowest display order) of each variable product with up to four values,
    /// in one query, for the option chips on product cards.
    /// </summary>
    private async Task<IReadOnlyDictionary<int, ProductOptionPreviewDto>> LoadOptionPreviewsAsync(
        IEnumerable<Product> products,
        CancellationToken cancellationToken)
    {
        var ids = products
            .Where(p => p.ProductType == ProductType.Variable)
            .Select(p => p.Id)
            .Distinct()
            .ToList();
        if (ids.Count == 0)
            return new Dictionary<int, ProductOptionPreviewDto>();

        var options = await _db.ProductOptions
            .AsNoTracking()
            .Where(o => ids.Contains(o.ProductId) && !o.IsDeleted)
            .Select(o => new
            {
                o.ProductId,
                o.Id,
                o.Name,
                o.NameAr,
                o.DisplayOrder,
                Values = o.OptionValues
                    .Where(v => !v.IsDeleted)
                    .OrderBy(v => v.DisplayOrder)
                    .ThenBy(v => v.Id)
                    .Select(v => new { v.Value, v.ValueAr })
                    .ToList()
            })
            .ToListAsync(cancellationToken);

        return options
            .Where(o => o.Values.Count > 0)
            .GroupBy(o => o.ProductId)
            .ToDictionary(
                g => g.Key,
                g =>
                {
                    var first = g.OrderBy(o => o.DisplayOrder).ThenBy(o => o.Id).First();
                    return new ProductOptionPreviewDto
                    {
                        Name = first.Name,
                        NameAr = first.NameAr,
                        Values = first.Values
                            .Take(4)
                            .Select(v => new ProductOptionPreviewValueDto { Value = v.Value, ValueAr = v.ValueAr })
                            .ToList(),
                        TotalValues = first.Values.Count
                    };
                });
    }

    /// <summary>Approved-review average and count per product, in one grouped query.</summary>
    private async Task<IReadOnlyDictionary<int, (double Average, int Count)>> LoadRatingsAsync(
        IEnumerable<int> productIds,
        CancellationToken cancellationToken)
    {
        var ids = productIds.Distinct().ToList();
        if (ids.Count == 0)
            return new Dictionary<int, (double, int)>();

        var rows = await _db.Reviews
            .AsNoTracking()
            .Where(r => r.IsApproved && r.ProductId != null && ids.Contains(r.ProductId.Value))
            .GroupBy(r => r.ProductId!.Value)
            .Select(g => new { ProductId = g.Key, Count = g.Count(), Average = g.Average(r => (double)r.Rating) })
            .ToListAsync(cancellationToken);

        return rows.ToDictionary(r => r.ProductId, r => (Math.Round(r.Average, 1), r.Count));
    }

    private static ProductListItemDto MapListItem(
        Product p,
        IReadOnlyDictionary<int, (double Average, int Count)>? ratings = null,
        IReadOnlyDictionary<int, ProductOptionPreviewDto>? optionPreviews = null)
    {
        var (price, listPrice, inStock, displayVariantId) = ResolveDisplayPricing(p);
        var gallery = p.Images.OrderBy(i => i.DisplayOrder).Select(i => i.ImageUrl).ToList();
        var image = gallery.FirstOrDefault() ?? p.ImageUrl;
        var secondImage = gallery.Skip(1).FirstOrDefault(url => !string.IsNullOrEmpty(url) && url != image);
        var stock = displayVariantId is int variantId
            ? p.Variants.FirstOrDefault(v => v.Id == variantId)?.StockQuantity ?? 0
            : p.ProductType == ProductType.Simple
                ? p.StockQuantity
                : p.Variants.Where(v => !v.IsDeleted).Sum(v => v.StockQuantity);
        var rating = ratings is not null && ratings.TryGetValue(p.Id, out var r) ? r : (Average: 0d, Count: 0);

        return new ProductListItemDto
        {
            Id = p.Id,
            Slug = p.GetSlug(),
            Title = p.Title,
            TitleAr = p.TitleAr,
            Price = price,
            ListPrice = listPrice,
            InStock = inStock,
            ImageUrl = image,
            CategoryId = p.CategryId,
            CategoryName = p.Category?.Name,
            BrandId = p.BrandId,
            BrandName = p.Brand?.Name,
            BrandNameAr = string.IsNullOrWhiteSpace(p.Brand?.NameAr) ? null : p.Brand.NameAr,
            IsNew = p.IsNew,
            IsTrending = p.IsTrending,
            DisplayVariantId = displayVariantId,
            ProductType = p.ProductType.ToString(),
            AverageRating = rating.Average,
            ReviewCount = rating.Count,
            StockQuantity = Math.Max(0, stock),
            SecondImageUrl = secondImage,
            OptionPreview = optionPreviews is not null && optionPreviews.TryGetValue(p.Id, out var preview) ? preview : null
        };
    }

    private static ProductDetailDto MapDetail(
        Product p,
        IReadOnlyList<StorefrontProductOptionDto> options,
        IReadOnlyList<StorefrontProductVariantDto> variants)
    {
        var (price, inStock) = ResolvePriceAndStock(p);
        var images = p.Images
            .Where(i => i.ImageInfo == null)
            .OrderBy(i => i.DisplayOrder)
            .Select(i => i.ImageUrl)
            .ToList();

        if (images.Count == 0 && !string.IsNullOrEmpty(p.ImageUrl))
            images.Add(p.ImageUrl);

        return new ProductDetailDto
        {
            Id = p.Id,
            Slug = p.GetSlug(),
            Title = p.Title,
            TitleAr = p.TitleAr,
            Description = p.Description,
            DescriptionAr = p.DescriptionAr,
            SuggestedUse = p.SuggestedUse,
            SuggestedUseAr = p.SuggestedUseAr,
            HealthNotes = p.HealthNotes,
            HealthNotesAr = p.HealthNotesAr,
            Specification = p.Specification,
            SpecificationAr = p.SpecificationAr,
            Price = price,
            ListPrice = p.ListPrice,
            InStock = inStock,
            StockQuantity = p.ProductType == ProductType.Simple
                ? p.StockQuantity
                : p.Variants.Where(v => !v.IsDeleted).Sum(v => v.StockQuantity),
            ProductType = p.ProductType.ToString(),
            ImageUrls = images,
            InfoImageUrls = p.Images
                .Where(i => i.ImageInfo != null && i.ImageUrl != "")
                .OrderBy(i => i.DisplayOrder)
                .ThenBy(i => i.Id)
                .Select(i => i.ImageUrl)
                .ToList(),
            AllowFreeDelivery = p.AllowFreeDelivery,
            FreeDeliveryMinimumAmount = p.FreeDeliveryMinimumAmount,
            Category = p.Category is null
                ? null
                : new CategoryDto
                {
                    Id = p.Category.Id,
                    Name = p.Category.Name,
                    NameAr = p.Category.NameAr,
                    ImageUrl = p.Category.ImageUrl
                },
            Brand = p.Brand is null
                ? null
                : new BrandDto
                {
                    Id = p.Brand.Id,
                    Name = p.Brand.Name,
                    NameAr = p.Brand.NameAr,
                    ImageUrl = p.Brand.ImageUrl
                },
            IsNew = p.IsNew,
            IsTrending = p.IsTrending,
            Options = options,
            Variants = variants
        };
    }

    private static (decimal price, bool inStock) ResolvePriceAndStock(Product p)
    {
        var (price, _, inStock, _) = ResolveDisplayPricing(p);
        return (price, inStock);
    }

    private static (decimal price, decimal listPrice, bool inStock, int? displayVariantId) ResolveDisplayPricing(Product p)
    {
        if (p.ProductType == ProductType.Variable)
        {
            var inStockVariants = p.Variants.Where(v => !v.IsDeleted && v.StockQuantity > 0).ToList();
            if (inStockVariants.Count == 0)
                return (p.Price, p.ListPrice, false, null);

            var bestVariant = inStockVariants.MinBy(v => v.Price)!;
            var listPrice = bestVariant.ListPrice is > 0 ? bestVariant.ListPrice.Value : p.ListPrice;
            return (bestVariant.Price, listPrice, true, bestVariant.Id);
        }

        return (p.Price, p.ListPrice, p.StockQuantity > 0, null);
    }
}
