using IdealWeightNutrition.Domain.Catalogue;
using IdealWeightNutrition.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace IdealWeightNutrition.Infrastructure.Services;

/// <summary>A product, or one variant of it, as the admin page of a flash sale or combo lists it.</summary>
internal sealed record OfferProduct(
    string Title, string? TitleAr, string? VariantName, string? VariantNameAr, decimal? NormalPrice, string? ImageUrl)
{
    public static async Task<Func<int, int?, OfferProduct>> LoadAsync(
        AppDbContext db,
        IReadOnlyCollection<(int ProductId, int? VariantId)> items,
        CancellationToken cancellationToken)
    {
        var productIds = items.Select(i => i.ProductId).Distinct().ToList();
        var products = productIds.Count == 0
            ? []
            : await db.Products.AsNoTracking()
                .Include(p => p.Variants.Where(v => !v.IsDeleted))
                .Where(p => productIds.Contains(p.Id))
                .ToDictionaryAsync(p => p.Id, cancellationToken);
        var names = await OrderLineNames.LoadVariantNamesAsync(
            db, items.Select(i => i.VariantId ?? 0).Where(id => id > 0).Distinct().ToList(), cancellationToken);

        return (productId, variantId) =>
        {
            var product = products.GetValueOrDefault(productId);
            var (name, nameAr) = names.GetValueOrDefault(variantId ?? 0);
            return new OfferProduct(
                product?.Title ?? $"Product #{productId}", product?.TitleAr, name, nameAr,
                product is null ? null : PriceOf(product, variantId), product?.ImageUrl);
        };
    }

    /// <summary>
    /// What one piece costs outside the offer. For a product with variants and none named this is the
    /// cheapest one, because the offer holds for that one too.
    /// </summary>
    public static decimal PriceOf(Product product, int? variantId)
    {
        if (variantId is > 0)
            return product.Variants.FirstOrDefault(v => v.Id == variantId && !v.IsDeleted)?.Price ?? product.Price;

        var variants = product.ProductType == ProductType.Variable ? product.Variants.Where(v => !v.IsDeleted).ToList() : [];
        return variants.Count > 0 ? variants.Min(v => v.Price) : product.Price;
    }
}
