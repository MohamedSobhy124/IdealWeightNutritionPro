using IdealWeightNutrition.Contracts.Orders;
using IdealWeightNutrition.Domain.Catalogue;
using IdealWeightNutrition.Domain.Checkout;
using IdealWeightNutrition.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace IdealWeightNutrition.Infrastructure.Services;

/// <summary>What was bought on one order line.</summary>
/// <param name="Title">The product. For a combo this is its first product, which is what the line stores.</param>
/// <param name="Contents">The goods in one combo, as the combo is set up now. Empty for a single product.</param>
internal sealed record OrderLineName(
    string Title,
    string? TitleAr,
    string Slug,
    string? VariantName,
    string? VariantNameAr,
    string? ComboName,
    string? ComboNameAr,
    IReadOnlyList<OrderLineContentDto> Contents)
{
    /// <summary>One line of English text, for the invoice, emails and alerts.</summary>
    public string Text => ComboName ?? OrderLineNames.WithVariant(Title, VariantName);

    /// <summary>The combo's goods as text, or null for a single product.</summary>
    public string? Details => Contents.Count == 0
        ? null
        : "Each contains: " + string.Join(", ", Contents.Select(c =>
            $"{c.Quantity} x {OrderLineNames.WithVariant(c.Title, c.VariantName)}"));
}

/// <summary>Names order lines the same way on every screen, invoice and email.</summary>
internal static class OrderLineNames
{
    public static string WithVariant(string title, string? variantName) =>
        string.IsNullOrEmpty(variantName) ? title : $"{title} ({variantName})";

    /// <returns>One name per order line, by <see cref="OrderDetail.Id"/>.</returns>
    public static async Task<IReadOnlyDictionary<int, OrderLineName>> NameLinesAsync(
        this AppDbContext db,
        IReadOnlyCollection<OrderDetail> details,
        CancellationToken cancellationToken)
    {
        var comboIds = details.Where(d => d.ComboOfferId is > 0).Select(d => d.ComboOfferId!.Value).Distinct().ToList();
        var combos = comboIds.Count == 0
            ? []
            : await db.ComboOffers.AsNoTracking()
                .Include(c => c.Items.Where(i => !i.IsDeleted && i.Quantity > 0))
                .Where(c => comboIds.Contains(c.Id))
                .ToDictionaryAsync(c => c.Id, cancellationToken);
        var comboItems = combos.Values.SelectMany(c => c.Items).ToList();

        var productIds = details.Select(d => d.ProductId).Concat(comboItems.Select(i => i.ProductId)).Distinct().ToList();
        var products = await db.Products.AsNoTracking()
            .Where(p => productIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, cancellationToken);
        var variants = await LoadVariantNamesAsync(
            db,
            details.Select(d => d.ProductVariantId).Concat(comboItems.Select(i => i.ProductVariantId))
                .OfType<int>().Where(id => id > 0).Distinct().ToList(),
            cancellationToken);

        string Title(int productId) => products.GetValueOrDefault(productId)?.Title ?? $"Product #{productId}";
        string? TitleAr(int productId) =>
            products.GetValueOrDefault(productId)?.TitleAr is { } ar && !string.IsNullOrWhiteSpace(ar) ? ar : null;
        (string? En, string? Ar) Variant(int? variantId) =>
            variantId is > 0 ? variants.GetValueOrDefault(variantId.Value) : default;

        return details.ToDictionary(d => d.Id, d =>
        {
            var combo = d.ComboOfferId is > 0 ? combos.GetValueOrDefault(d.ComboOfferId.Value) : null;
            var variant = Variant(d.ProductVariantId);
            return new OrderLineName(
                Title(d.ProductId),
                TitleAr(d.ProductId),
                products.GetValueOrDefault(d.ProductId)?.GetSlug() ?? d.ProductId.ToString(),
                variant.En,
                variant.Ar,
                combo?.Name,
                combo is null || string.IsNullOrWhiteSpace(combo.NameAr) ? combo?.Name : combo.NameAr,
                combo is null
                    ? []
                    : combo.Items.OrderBy(i => i.DisplayOrder).ThenBy(i => i.Id).Select(i => new OrderLineContentDto
                    {
                        ProductId = i.ProductId,
                        Title = Title(i.ProductId),
                        TitleAr = TitleAr(i.ProductId),
                        VariantName = Variant(i.ProductVariantId).En,
                        VariantNameAr = Variant(i.ProductVariantId).Ar,
                        Quantity = i.Quantity
                    }).ToList());
        });
    }

    /// <summary>"Flavour: Chocolate / Size: 2 kg". A variant without options falls back to its SKU.</summary>
    internal static async Task<Dictionary<int, (string? En, string? Ar)>> LoadVariantNamesAsync(
        AppDbContext db,
        List<int> variantIds,
        CancellationToken cancellationToken)
    {
        if (variantIds.Count == 0)
            return [];

        var variants = await db.Set<ProductVariant>().AsNoTracking()
            .Include(v => v.VariantOptionValues).ThenInclude(l => l.OptionValue).ThenInclude(v => v!.ProductOption)
            .Where(v => variantIds.Contains(v.Id))
            .ToListAsync(cancellationToken);

        return variants.ToDictionary(v => v.Id, v =>
        {
            var values = v.VariantOptionValues
                .Where(l => l.OptionValue?.ProductOption is not null)
                .Select(l => l.OptionValue!)
                .OrderBy(value => value.ProductOption!.DisplayOrder).ThenBy(value => value.Id)
                .ToList();
            var sku = string.IsNullOrWhiteSpace(v.Sku) ? null : v.Sku;
            if (values.Count == 0)
                return (sku, sku);

            return (
                (string?)string.Join(" / ", values.Select(x => $"{x.ProductOption!.Name}: {x.Value}")),
                (string?)string.Join(" / ", values.Select(x => $"{Arabic(x.ProductOption!.NameAr, x.ProductOption.Name)}: {Arabic(x.ValueAr, x.Value)}")));
        });
    }

    private static string Arabic(string? arabic, string english) => string.IsNullOrWhiteSpace(arabic) ? english : arabic;
}
