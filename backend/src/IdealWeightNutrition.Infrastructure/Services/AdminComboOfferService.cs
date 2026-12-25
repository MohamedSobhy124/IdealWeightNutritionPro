using IdealWeightNutrition.Domain.Catalogue;
using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Contracts.Admin;
using IdealWeightNutrition.Domain.Promotions;
using IdealWeightNutrition.Infrastructure.Persistence;
using IdealWeightNutrition.Infrastructure.Storage;
using Microsoft.EntityFrameworkCore;

namespace IdealWeightNutrition.Infrastructure.Services;

internal sealed class AdminComboOfferService : IAdminComboOfferService
{
    private readonly AppDbContext _db;
    private readonly LegacyImageStorage _images;
    private readonly IDateTimeProvider _clock;

    public AdminComboOfferService(AppDbContext db, LegacyImageStorage images, IDateTimeProvider clock)
    {
        _db = db;
        _images = images;
        _clock = clock;
    }

    public async Task<IReadOnlyList<AdminComboOfferListItemDto>> ListAsync(
        bool includeDeleted,
        CancellationToken cancellationToken = default)
    {
        var query = _db.ComboOffers.AsNoTracking();
        if (!includeDeleted)
            query = query.Where(c => !c.IsDeleted);

        var combos = await query
            .Include(c => c.Items.Where(i => !i.IsDeleted))
            .OrderBy(c => c.DisplayOrder)
            .ThenByDescending(c => c.StartDate)
            .ToListAsync(cancellationToken);

        // The same stock and price rules as the shop, so both always agree.
        var products = await ComboOfferService.LoadProductsAsync(_db, combos, cancellationToken);
        var now = _clock.Now;
        return combos.Select(c =>
        {
            var original = ComboOfferService.CalculateOriginalPrice(c, products);
            return new AdminComboOfferListItemDto
            {
                Id = c.Id,
                Name = c.Name,
                NameAr = c.NameAr,
                ImageUrl = c.ImageUrl,
                ComboPrice = c.ComboPrice,
                OriginalPrice = original,
                SavingsPercent = ComboOfferService.CalculateSavingsPercent(original, (double)c.ComboPrice),
                InStock = ComboOfferService.IsInStock(c, products),
                StartDate = c.StartDate,
                EndDate = c.EndDate,
                IsActive = c.IsActive,
                IsDeleted = c.IsDeleted,
                State = CampaignDates.State(c.IsActive, c.StartDate, c.EndDate, now),
                ItemCount = c.Items.Count,
                DisplayOrder = c.DisplayOrder
            };
        }).ToList();
    }

    public async Task<AdminComboOfferDetailDto?> GetAsync(int id, CancellationToken cancellationToken = default)
    {
        var combo = await _db.ComboOffers
            .AsNoTracking()
            .Include(c => c.Items)
            .Include(c => c.Images)
            .FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

        return combo is null ? null : await MapDetailAsync(combo, cancellationToken);
    }

    public async Task<AdminComboOfferDetailDto> CreateAsync(
        UpsertAdminComboOfferRequest request,
        CancellationToken cancellationToken = default)
    {
        ValidateRequest(request);

        var combo = new ComboOffer
        {
            Name = request.Name.Trim(),
            NameAr = request.NameAr.Trim(),
            Description = request.Description?.Trim() ?? string.Empty,
            DescriptionAr = request.DescriptionAr?.Trim() ?? string.Empty,
            ImageUrl = request.ImageUrl?.Trim() ?? string.Empty,
            ComboPrice = request.ComboPrice,
            StartDate = request.StartDate,
            EndDate = CampaignDates.LastMoment(request.EndDate),
            IsActive = request.IsActive,
            IsDeleted = false,
            MinimumQuantity = request.MinimumQuantity,
            MaximumQuantity = request.MaximumQuantity,
            DisplayOrder = request.DisplayOrder,
            AllowFreeDelivery = request.AllowFreeDelivery,
            FreeDeliveryMinimumAmount = request.AllowFreeDelivery ? request.FreeDeliveryMinimumAmount : 0
        };

        _db.ComboOffers.Add(combo);
        await _db.SaveChangesAsync(cancellationToken);
        return await MapDetailAsync(combo, cancellationToken);
    }

    public async Task<AdminComboOfferDetailDto> UpdateAsync(
        int id,
        UpsertAdminComboOfferRequest request,
        CancellationToken cancellationToken = default)
    {
        ValidateRequest(request);

        var combo = await _db.ComboOffers
            .Include(c => c.Items)
            .Include(c => c.Images)
            .FirstOrDefaultAsync(c => c.Id == id, cancellationToken)
            ?? throw new InvalidOperationException("Combo offer not found.");

        combo.Name = request.Name.Trim();
        combo.NameAr = request.NameAr.Trim();
        combo.Description = request.Description?.Trim() ?? string.Empty;
        combo.DescriptionAr = request.DescriptionAr?.Trim() ?? string.Empty;
        combo.ImageUrl = request.ImageUrl?.Trim() ?? string.Empty;
        combo.ComboPrice = request.ComboPrice;
        combo.StartDate = request.StartDate;
        combo.EndDate = CampaignDates.LastMoment(request.EndDate);
        combo.IsActive = request.IsActive;
        combo.MinimumQuantity = request.MinimumQuantity;
        combo.MaximumQuantity = request.MaximumQuantity;
        combo.DisplayOrder = request.DisplayOrder;
        combo.AllowFreeDelivery = request.AllowFreeDelivery;
        combo.FreeDeliveryMinimumAmount = request.AllowFreeDelivery ? request.FreeDeliveryMinimumAmount : 0;

        await _db.SaveChangesAsync(cancellationToken);
        return await MapDetailAsync(combo, cancellationToken);
    }

    public async Task ToggleActiveAsync(int id, CancellationToken cancellationToken = default)
    {
        var combo = await _db.ComboOffers.FirstOrDefaultAsync(c => c.Id == id && !c.IsDeleted, cancellationToken)
            ?? throw new InvalidOperationException("Combo offer not found.");

        combo.IsActive = !combo.IsActive;
        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task SoftDeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        var combo = await _db.ComboOffers.FirstOrDefaultAsync(c => c.Id == id && !c.IsDeleted, cancellationToken)
            ?? throw new InvalidOperationException("Combo offer not found.");

        combo.IsDeleted = true;
        combo.IsActive = false;
        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task RestoreAsync(int id, CancellationToken cancellationToken = default)
    {
        var combo = await _db.ComboOffers.FirstOrDefaultAsync(c => c.Id == id && c.IsDeleted, cancellationToken)
            ?? throw new InvalidOperationException("Combo offer not found.");

        combo.IsDeleted = false;
        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task<AdminComboOfferItemDto> AddItemAsync(
        int comboOfferId,
        AddAdminComboOfferItemRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request.ProductId <= 0)
            throw new InvalidOperationException("Product is required.");
        if (request.Quantity <= 0)
            throw new InvalidOperationException("Quantity must be at least 1.");

        var combo = await _db.ComboOffers.FirstOrDefaultAsync(c => c.Id == comboOfferId && !c.IsDeleted, cancellationToken)
            ?? throw new InvalidOperationException("Combo offer not found.");

        var productExists = await _db.Products.AnyAsync(p => p.Id == request.ProductId && !p.IsDeleted, cancellationToken);
        if (!productExists)
            throw new InvalidOperationException("Product not found.");

        if (request.ProductVariantId is > 0)
        {
            var variantExists = await _db.Set<ProductVariant>().AnyAsync(
                v => v.Id == request.ProductVariantId && v.ProductId == request.ProductId && !v.IsDeleted,
                cancellationToken);
            if (!variantExists)
                throw new InvalidOperationException("Product variant not found.");
        }

        var duplicate = await _db.ComboOfferItems.AnyAsync(
            i => i.ComboOfferId == comboOfferId &&
                 i.ProductId == request.ProductId &&
                 i.ProductVariantId == request.ProductVariantId &&
                 !i.IsDeleted,
            cancellationToken);
        if (duplicate)
            throw new InvalidOperationException("This product is already in the combo offer.");

        var maxOrder = await _db.ComboOfferItems
            .Where(i => i.ComboOfferId == comboOfferId && !i.IsDeleted)
            .Select(i => (int?)i.DisplayOrder)
            .MaxAsync(cancellationToken) ?? 0;

        var item = new ComboOfferItem
        {
            ComboOfferId = combo.Id,
            ProductId = request.ProductId,
            ProductVariantId = request.ProductVariantId,
            Quantity = request.Quantity,
            IsRequired = request.IsRequired,
            DisplayOrder = maxOrder + 1,
            IsDeleted = false
        };

        _db.ComboOfferItems.Add(item);
        await _db.SaveChangesAsync(cancellationToken);

        var product = await _db.Products.AsNoTracking()
            .FirstAsync(p => p.Id == request.ProductId, cancellationToken);

        return MapItem(item, product.Title, await VariantNamesAsync([item.ProductVariantId], cancellationToken));
    }

    public async Task RemoveItemAsync(int itemId, CancellationToken cancellationToken = default)
    {
        var item = await _db.ComboOfferItems.FirstOrDefaultAsync(i => i.Id == itemId && !i.IsDeleted, cancellationToken)
            ?? throw new InvalidOperationException("Combo offer item not found.");

        item.IsDeleted = true;
        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task<AdminComboOfferItemDto> UpdateItemAsync(
        int comboOfferId,
        int itemId,
        UpdateAdminComboOfferItemRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request.Quantity <= 0)
            throw new InvalidOperationException("Quantity must be at least 1.");
        if (request.DisplayOrder < 0)
            throw new InvalidOperationException("Display order cannot be negative.");

        var item = await _db.ComboOfferItems.FirstOrDefaultAsync(
                i => i.Id == itemId && i.ComboOfferId == comboOfferId && !i.IsDeleted, cancellationToken)
            ?? throw new InvalidOperationException("Combo offer item not found.");

        item.Quantity = request.Quantity;
        item.DisplayOrder = request.DisplayOrder;
        item.IsRequired = request.IsRequired;
        await _db.SaveChangesAsync(cancellationToken);

        var title = await _db.Products.AsNoTracking()
            .Where(p => p.Id == item.ProductId)
            .Select(p => p.Title)
            .FirstOrDefaultAsync(cancellationToken) ?? $"Product #{item.ProductId}";
        return MapItem(item, title, await VariantNamesAsync([item.ProductVariantId], cancellationToken));
    }

    public async Task<AdminComboOfferImageDto> AddImageAsync(
        int comboOfferId,
        Stream fileStream,
        string fileName,
        string? imageInfo,
        CancellationToken cancellationToken = default)
    {
        var combo = await _db.ComboOffers.Include(c => c.Images)
            .FirstOrDefaultAsync(c => c.Id == comboOfferId && !c.IsDeleted, cancellationToken)
            ?? throw new InvalidOperationException("Combo offer not found.");

        var imageUrl = await _images.SaveAsync(LegacyMediaFolder.ComboOffers, fileStream, fileName, cancellationToken);
        var image = new ComboOfferImage
        {
            ComboOfferId = combo.Id,
            ImageUrl = imageUrl,
            DisplayOrder = combo.Images.Count == 0 ? 0 : combo.Images.Max(i => i.DisplayOrder) + 1,
            ImageInfo = string.IsNullOrWhiteSpace(imageInfo) ? null : imageInfo.Trim()
        };
        _db.ComboOfferImages.Add(image);

        if (string.IsNullOrEmpty(combo.ImageUrl))
            combo.ImageUrl = imageUrl;

        await _db.SaveChangesAsync(cancellationToken);
        return MapImage(image);
    }

    public async Task DeleteImageAsync(int comboOfferId, int imageId, CancellationToken cancellationToken = default)
    {
        var combo = await _db.ComboOffers.Include(c => c.Images)
            .FirstOrDefaultAsync(c => c.Id == comboOfferId, cancellationToken)
            ?? throw new InvalidOperationException("Combo offer not found.");
        var image = combo.Images.FirstOrDefault(i => i.Id == imageId)
            ?? throw new InvalidOperationException("Image not found.");

        _db.ComboOfferImages.Remove(image);
        if (string.Equals(combo.ImageUrl, image.ImageUrl, StringComparison.OrdinalIgnoreCase))
        {
            combo.ImageUrl = combo.Images
                .Where(i => i.Id != imageId)
                .OrderBy(i => i.DisplayOrder)
                .Select(i => i.ImageUrl)
                .FirstOrDefault() ?? string.Empty;
        }

        await _db.SaveChangesAsync(cancellationToken);
        try { _images.DeleteIfExists(image.ImageUrl); } catch { /* best effort */ }
    }

    private static AdminComboOfferImageDto MapImage(ComboOfferImage i) => new()
    {
        Id = i.Id,
        ImageUrl = i.ImageUrl,
        DisplayOrder = i.DisplayOrder,
        ImageInfo = i.ImageInfo
    };

    public async Task<AdminImageUploadResultDto> UploadImageAsync(
        int id,
        Stream fileStream,
        string fileName,
        CancellationToken cancellationToken = default)
    {
        var combo = await _db.ComboOffers.FirstOrDefaultAsync(c => c.Id == id && !c.IsDeleted, cancellationToken)
            ?? throw new InvalidOperationException("Combo offer not found.");

        var previousUrl = combo.ImageUrl;
        var imageUrl = await _images.SaveAsync(LegacyMediaFolder.ComboOffers, fileStream, fileName, cancellationToken);
        combo.ImageUrl = imageUrl;
        await _db.SaveChangesAsync(cancellationToken);

        if (!string.IsNullOrEmpty(previousUrl) && !string.Equals(previousUrl, imageUrl, StringComparison.OrdinalIgnoreCase))
            _images.DeleteIfExists(previousUrl);

        return new AdminImageUploadResultDto { ImageUrl = imageUrl };
    }

    private static void ValidateRequest(UpsertAdminComboOfferRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            throw new InvalidOperationException("Combo offer name is required.");
        if (string.IsNullOrWhiteSpace(request.NameAr))
            throw new InvalidOperationException("Arabic name is required.");
        if (request.ComboPrice <= 0)
            throw new InvalidOperationException("Combo price must be greater than 0.");
        CampaignDates.Validate(request.StartDate, request.EndDate);
        if (request.MinimumQuantity <= 0)
            throw new InvalidOperationException("Minimum quantity must be at least 1.");
        if (request.MaximumQuantity is <= 0)
            throw new InvalidOperationException("Maximum quantity must be greater than 0 when set.");
        if (request.FreeDeliveryMinimumAmount < 0 || double.IsNaN(request.FreeDeliveryMinimumAmount))
            throw new InvalidOperationException("Free delivery minimum amount must be 0 or greater.");
    }

    private async Task<AdminComboOfferDetailDto> MapDetailAsync(ComboOffer combo, CancellationToken cancellationToken)
    {
        var items = combo.Items.Where(i => !i.IsDeleted).ToList();
        var productIds = items.Select(i => i.ProductId).Distinct().ToList();
        var products = productIds.Count == 0
            ? new Dictionary<int, string>()
            : await _db.Products.AsNoTracking()
                .Where(p => productIds.Contains(p.Id))
                .ToDictionaryAsync(p => p.Id, p => p.Title, cancellationToken);
        var variants = await VariantNamesAsync(items.Select(i => i.ProductVariantId), cancellationToken);

        return new AdminComboOfferDetailDto
        {
            Id = combo.Id,
            Name = combo.Name,
            NameAr = combo.NameAr,
            Description = combo.Description,
            DescriptionAr = combo.DescriptionAr,
            ImageUrl = combo.ImageUrl,
            ComboPrice = combo.ComboPrice,
            StartDate = combo.StartDate,
            EndDate = combo.EndDate,
            IsActive = combo.IsActive,
            IsDeleted = combo.IsDeleted,
            State = CampaignDates.State(combo.IsActive, combo.StartDate, combo.EndDate, _clock.Now),
            MinimumQuantity = combo.MinimumQuantity,
            MaximumQuantity = combo.MaximumQuantity,
            DisplayOrder = combo.DisplayOrder,
            AllowFreeDelivery = combo.AllowFreeDelivery,
            FreeDeliveryMinimumAmount = combo.FreeDeliveryMinimumAmount,
            Items = items
                .OrderBy(i => i.DisplayOrder)
                .Select(i => MapItem(i, products.GetValueOrDefault(i.ProductId, $"Product #{i.ProductId}"), variants))
                .ToList(),
            Images = combo.Images
                .OrderBy(i => i.DisplayOrder)
                .ThenBy(i => i.Id)
                .Select(MapImage)
                .ToList()
        };
    }

    private Task<Dictionary<int, (string? En, string? Ar)>> VariantNamesAsync(
        IEnumerable<int?> ids, CancellationToken cancellationToken) =>
        OrderLineNames.LoadVariantNamesAsync(
            _db, ids.OfType<int>().Where(id => id > 0).Distinct().ToList(), cancellationToken);

    private static AdminComboOfferItemDto MapItem(
        ComboOfferItem item,
        string productTitle,
        Dictionary<int, (string? En, string? Ar)> variants) => new()
    {
        Id = item.Id,
        ProductId = item.ProductId,
        ProductVariantId = item.ProductVariantId,
        ProductTitle = productTitle,
        VariantName = variants.GetValueOrDefault(item.ProductVariantId ?? 0).En,
        VariantNameAr = variants.GetValueOrDefault(item.ProductVariantId ?? 0).Ar,
        Quantity = item.Quantity,
        IsRequired = item.IsRequired,
        DisplayOrder = item.DisplayOrder,
        IsDeleted = item.IsDeleted
    };
}
