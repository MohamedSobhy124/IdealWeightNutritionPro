using IdealWeightNutrition.Domain.Catalogue;
using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Contracts.Admin;
using IdealWeightNutrition.Domain.Promotions;
using IdealWeightNutrition.Infrastructure.Persistence;
using IdealWeightNutrition.Infrastructure.Storage;
using Microsoft.EntityFrameworkCore;

namespace IdealWeightNutrition.Infrastructure.Services;

internal sealed class AdminFlashSaleService : IAdminFlashSaleService
{
    private readonly AppDbContext _db;
    private readonly IDateTimeProvider _clock;
    private readonly LegacyImageStorage _images;

    public AdminFlashSaleService(AppDbContext db, IDateTimeProvider clock, LegacyImageStorage images)
    {
        _db = db;
        _clock = clock;
        _images = images;
    }

    public async Task<IReadOnlyList<AdminFlashSaleListItemDto>> ListAsync(
        bool includeDeleted,
        CancellationToken cancellationToken = default)
    {
        var query = _db.FlashSales.AsNoTracking();
        if (!includeDeleted)
            query = query.Where(f => !f.IsDeleted);

        var now = _clock.Now;
        return await query
            .OrderByDescending(f => f.StartDate)
            .Select(f => new AdminFlashSaleListItemDto
            {
                Id = f.Id,
                Name = f.Name,
                NameAr = f.NameAr,
                ImageUrl = f.ImageUrl,
                StartDate = f.StartDate,
                EndDate = f.EndDate,
                IsActive = f.IsActive,
                IsDeleted = f.IsDeleted,
                State = CampaignDates.State(f.IsActive, f.StartDate, f.EndDate, now),
                ItemCount = f.Items.Count(i => !i.IsDeleted)
            })
            .ToListAsync(cancellationToken);
    }

    public async Task<AdminFlashSaleDetailDto?> GetAsync(int id, CancellationToken cancellationToken = default)
    {
        var sale = await _db.FlashSales
            .AsNoTracking()
            .Include(f => f.Items)
            .FirstOrDefaultAsync(f => f.Id == id, cancellationToken);

        return sale is null ? null : await MapDetailAsync(sale, cancellationToken);
    }

    public async Task<AdminFlashSaleDetailDto> CreateAsync(
        UpsertAdminFlashSaleRequest request,
        CancellationToken cancellationToken = default)
    {
        ValidateRequest(request);

        var now = _clock.Now;
        var sale = new FlashSale
        {
            Name = request.Name.Trim(),
            NameAr = request.NameAr.Trim(),
            Description = request.Description?.Trim() ?? string.Empty,
            DescriptionAr = request.DescriptionAr?.Trim() ?? string.Empty,
            ImageUrl = request.ImageUrl?.Trim() ?? string.Empty,
            StartDate = request.StartDate,
            EndDate = CampaignDates.LastMoment(request.EndDate),
            IsActive = request.IsActive,
            IsDeleted = false,
            CreatedDate = now
        };

        _db.FlashSales.Add(sale);
        await _db.SaveChangesAsync(cancellationToken);
        return await MapDetailAsync(sale, cancellationToken);
    }

    public async Task<AdminFlashSaleDetailDto> UpdateAsync(
        int id,
        UpsertAdminFlashSaleRequest request,
        CancellationToken cancellationToken = default)
    {
        ValidateRequest(request);

        var sale = await _db.FlashSales
            .Include(f => f.Items)
            .FirstOrDefaultAsync(f => f.Id == id, cancellationToken)
            ?? throw new InvalidOperationException("Flash sale not found.");

        sale.Name = request.Name.Trim();
        sale.NameAr = request.NameAr.Trim();
        sale.Description = request.Description?.Trim() ?? string.Empty;
        sale.DescriptionAr = request.DescriptionAr?.Trim() ?? string.Empty;
        sale.ImageUrl = request.ImageUrl?.Trim() ?? string.Empty;
        sale.StartDate = request.StartDate;
        sale.EndDate = CampaignDates.LastMoment(request.EndDate);
        sale.IsActive = request.IsActive;

        await _db.SaveChangesAsync(cancellationToken);
        return await MapDetailAsync(sale, cancellationToken);
    }

    public async Task ToggleActiveAsync(int id, CancellationToken cancellationToken = default)
    {
        var sale = await _db.FlashSales.FirstOrDefaultAsync(f => f.Id == id && !f.IsDeleted, cancellationToken)
            ?? throw new InvalidOperationException("Flash sale not found.");

        sale.IsActive = !sale.IsActive;
        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task SoftDeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        var sale = await _db.FlashSales.FirstOrDefaultAsync(f => f.Id == id && !f.IsDeleted, cancellationToken)
            ?? throw new InvalidOperationException("Flash sale not found.");

        sale.IsDeleted = true;
        sale.IsActive = false;
        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task RestoreAsync(int id, CancellationToken cancellationToken = default)
    {
        var sale = await _db.FlashSales.FirstOrDefaultAsync(f => f.Id == id && f.IsDeleted, cancellationToken)
            ?? throw new InvalidOperationException("Flash sale not found.");

        sale.IsDeleted = false;
        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task<AdminFlashSaleItemDto> AddItemAsync(
        int flashSaleId,
        AddAdminFlashSaleItemRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request.ProductId <= 0)
            throw new InvalidOperationException("Product is required.");
        if (request.FlashSalePrice <= 0)
            throw new InvalidOperationException("Flash sale price must be greater than 0.");
        if (request.FlashSaleQuantity <= 0)
            throw new InvalidOperationException("Flash sale quantity must be at least 1.");

        var sale = await _db.FlashSales.FirstOrDefaultAsync(f => f.Id == flashSaleId && !f.IsDeleted, cancellationToken)
            ?? throw new InvalidOperationException("Flash sale not found.");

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

        var duplicate = await _db.FlashSaleItems.AnyAsync(
            i => i.FlashSaleId == flashSaleId &&
                 i.ProductId == request.ProductId &&
                 i.ProductVariantId == request.ProductVariantId &&
                 !i.IsDeleted,
            cancellationToken);
        if (duplicate)
            throw new InvalidOperationException("This product is already in the flash sale.");

        var now = _clock.Now;
        var item = new FlashSaleItem
        {
            FlashSaleId = sale.Id,
            ProductId = request.ProductId,
            ProductVariantId = request.ProductVariantId,
            FlashSalePrice = request.FlashSalePrice,
            FlashSaleQuantity = request.FlashSaleQuantity,
            FlashSaleQuantityCreated = request.FlashSaleQuantity,
            AddedDate = now,
            CreatedDate = now,
            IsDeleted = false
        };

        _db.FlashSaleItems.Add(item);
        await _db.SaveChangesAsync(cancellationToken);

        return MapItem(item, await OfferProduct.LoadAsync(_db, [(item.ProductId, item.ProductVariantId)], cancellationToken));
    }

    public async Task<AdminFlashSaleItemDto> UpdateItemAsync(
        int itemId,
        UpdateAdminFlashSaleItemRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request.FlashSalePrice is <= 0)
            throw new InvalidOperationException("Flash sale price must be greater than 0.");
        if (request.FlashSaleQuantity is <= 0)
            throw new InvalidOperationException("Flash sale quantity must be at least 1.");

        var item = await _db.FlashSaleItems.FirstOrDefaultAsync(i => i.Id == itemId && !i.IsDeleted, cancellationToken)
            ?? throw new InvalidOperationException("Flash sale item not found.");

        if (request.FlashSalePrice is { } price)
            item.FlashSalePrice = price;
        if (request.FlashSaleQuantity is { } quantity)
        {
            item.FlashSaleQuantityCreated += quantity - item.FlashSaleQuantity;
            item.FlashSaleQuantity = quantity;
        }

        await _db.SaveChangesAsync(cancellationToken);
        return MapItem(item, await OfferProduct.LoadAsync(_db, [(item.ProductId, item.ProductVariantId)], cancellationToken));
    }

    public async Task RemoveItemAsync(int itemId, CancellationToken cancellationToken = default)
    {
        var item = await _db.FlashSaleItems.FirstOrDefaultAsync(i => i.Id == itemId && !i.IsDeleted, cancellationToken)
            ?? throw new InvalidOperationException("Flash sale item not found.");

        item.IsDeleted = true;
        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task<AdminImageUploadResultDto> UploadImageAsync(
        int id,
        Stream fileStream,
        string fileName,
        CancellationToken cancellationToken = default)
    {
        var sale = await _db.FlashSales.FirstOrDefaultAsync(f => f.Id == id && !f.IsDeleted, cancellationToken)
            ?? throw new InvalidOperationException("Flash sale not found.");

        var previousUrl = sale.ImageUrl;
        var imageUrl = await _images.SaveAsync(LegacyMediaFolder.FlashSales, fileStream, fileName, cancellationToken);
        sale.ImageUrl = imageUrl;
        await _db.SaveChangesAsync(cancellationToken);

        if (!string.IsNullOrEmpty(previousUrl) && !string.Equals(previousUrl, imageUrl, StringComparison.OrdinalIgnoreCase))
            _images.DeleteIfExists(previousUrl);

        return new AdminImageUploadResultDto { ImageUrl = imageUrl };
    }

    private static void ValidateRequest(UpsertAdminFlashSaleRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            throw new InvalidOperationException("Flash sale name is required.");
        if (string.IsNullOrWhiteSpace(request.NameAr))
            throw new InvalidOperationException("Arabic name is required.");
        CampaignDates.Validate(request.StartDate, request.EndDate);
    }

    private async Task<AdminFlashSaleDetailDto> MapDetailAsync(FlashSale sale, CancellationToken cancellationToken)
    {
        var items = sale.Items.Where(i => !i.IsDeleted).ToList();
        var products = await OfferProduct.LoadAsync(
            _db, items.Select(i => (i.ProductId, i.ProductVariantId)).ToList(), cancellationToken);

        return new AdminFlashSaleDetailDto
        {
            Id = sale.Id,
            Name = sale.Name,
            NameAr = sale.NameAr,
            Description = sale.Description,
            DescriptionAr = sale.DescriptionAr,
            ImageUrl = sale.ImageUrl,
            StartDate = sale.StartDate,
            EndDate = sale.EndDate,
            IsActive = sale.IsActive,
            IsDeleted = sale.IsDeleted,
            State = CampaignDates.State(sale.IsActive, sale.StartDate, sale.EndDate, _clock.Now),
            CreatedDate = sale.CreatedDate,
            Items = items
                .OrderBy(i => i.AddedDate)
                .Select(i => MapItem(i, products))
                .ToList()
        };
    }

    private static AdminFlashSaleItemDto MapItem(FlashSaleItem item, Func<int, int?, OfferProduct> products)
    {
        var product = products(item.ProductId, item.ProductVariantId);
        return new AdminFlashSaleItemDto
        {
            Id = item.Id,
            ProductId = item.ProductId,
            ProductVariantId = item.ProductVariantId,
            ProductTitle = product.Title,
            ProductTitleAr = product.TitleAr,
            VariantName = product.VariantName,
            VariantNameAr = product.VariantNameAr,
            NormalPrice = product.NormalPrice,
            ImageUrl = product.ImageUrl,
            FlashSalePrice = item.FlashSalePrice,
            FlashSaleQuantity = item.FlashSaleQuantity,
            FlashSaleQuantityCreated = item.FlashSaleQuantityCreated,
            AddedDate = item.AddedDate,
            IsDeleted = item.IsDeleted
        };
    }
}
