using System.Net;
using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Domain.Catalogue;
using IdealWeightNutrition.Domain.Engagement;
using IdealWeightNutrition.Infrastructure.Options;
using IdealWeightNutrition.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IdealWeightNutrition.Infrastructure.Services;

internal sealed class StockNotificationFulfillmentService : IStockNotificationFulfillmentService
{
    private const int BatchSize = 200;

    private readonly AppDbContext _db;
    private readonly IEmailService _email;
    private readonly IDateTimeProvider _clock;
    private readonly AppUrlOptions _urls;
    private readonly ILogger<StockNotificationFulfillmentService> _logger;

    public StockNotificationFulfillmentService(
        AppDbContext db,
        IEmailService email,
        IDateTimeProvider clock,
        IOptions<AppUrlOptions> urls,
        ILogger<StockNotificationFulfillmentService> logger)
    {
        _db = db;
        _email = email;
        _clock = clock;
        _urls = urls.Value;
        _logger = logger;
    }

    public Task<int> ProcessPendingAsync(CancellationToken cancellationToken = default) =>
        ProcessBatchAsync(productId: null, productVariantId: null, cancellationToken);

    public Task<int> ProcessProductRestockedAsync(
        int productId,
        int? productVariantId = null,
        CancellationToken cancellationToken = default) =>
        ProcessBatchAsync(productId, productVariantId, cancellationToken);

    private async Task<int> ProcessBatchAsync(
        int? productId,
        int? productVariantId,
        CancellationToken cancellationToken)
    {
        var query = _db.StockNotifications
            .Where(s => !s.IsDeleted && s.IsActive && !s.IsNotified);

        if (productId is > 0)
            query = query.Where(s => s.ProductId == productId);

        if (productVariantId is > 0)
            query = query.Where(s => s.ProductVariantId == productVariantId);

        // Only what can be bought now, asked of the database: older requests for something that is still
        // sold out must not fill the batch and keep newer ones waiting for ever.
        var ready = await query
            .Where(s => _db.Products.Any(p => p.Id == s.ProductId && !p.IsDeleted
                && (s.ProductVariantId > 0
                    ? _db.Set<ProductVariant>().Any(v => v.Id == s.ProductVariantId && !v.IsDeleted && v.StockQuantity > 0)
                    : p.ProductType == ProductType.Variable
                        ? p.Variants.Any(v => !v.IsDeleted && v.StockQuantity > 0)
                        : p.StockQuantity > 0)))
            .OrderBy(s => s.CreatedDate)
            .ThenBy(s => s.Id)
            .Take(BatchSize)
            .ToListAsync(cancellationToken);

        if (ready.Count == 0)
            return 0;

        var productIds = ready.Select(s => s.ProductId).Distinct().ToList();
        var products = await _db.Products.AsNoTracking()
            .Where(p => productIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, cancellationToken);

        var variantIds = ready
            .Where(s => s.ProductVariantId is > 0)
            .Select(s => s.ProductVariantId!.Value)
            .Distinct()
            .ToList();

        var variants = variantIds.Count == 0
            ? new Dictionary<int, ProductVariant>()
            : await _db.Set<ProductVariant>().AsNoTracking()
                .Where(v => variantIds.Contains(v.Id))
                .ToDictionaryAsync(v => v.Id, cancellationToken);

        var sent = 0;
        foreach (var notification in ready)
        {
            try
            {
                await SendCustomerEmailAsync(notification, products[notification.ProductId], variants, cancellationToken);
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                _logger.LogWarning(
                    ex,
                    "Failed to send back-in-stock email for stock notification #{NotificationId}",
                    notification.Id);
                continue;
            }

            notification.IsNotified = true;
            notification.NotifiedDate = _clock.Now;
            notification.ModifiedDate = _clock.Now;
            // Saved one by one, also when the server is stopping: the email is out, and a restart in the
            // middle of the batch must not send it again.
            await _db.SaveChangesAsync(CancellationToken.None);
            sent++;
        }

        if (sent > 0)
            _logger.LogInformation("Sent {Count} back-in-stock customer notification(s).", sent);

        return sent;
    }

    private async Task SendCustomerEmailAsync(
        StockNotification notification,
        Product product,
        IReadOnlyDictionary<int, ProductVariant> variants,
        CancellationToken cancellationToken)
    {
        var slug = product.GetSlug();
        var productUrl = $"{_urls.FrontendBaseUrl.TrimEnd('/')}/product/{slug}";
        var encodedTitle = WebUtility.HtmlEncode(product.Title);

        string? variantLabel = null;
        if (notification.ProductVariantId is > 0
            && variants.TryGetValue(notification.ProductVariantId.Value, out var variant)
            && !string.IsNullOrWhiteSpace(variant.Sku))
        {
            variantLabel = variant.Sku;
        }

        var variantLine = variantLabel is null
            ? string.Empty
            : $"<p>Variant: <strong>{WebUtility.HtmlEncode(variantLabel)}</strong></p>";

        var body = $"""
            <p>Good news!</p>
            <p><strong>{encodedTitle}</strong> is back in stock and ready to order.</p>
            {variantLine}
            <p><a href="{productUrl}">Shop now</a></p>
            <p style="color:#6b7280;font-size:0.9rem;">You received this email because you asked to be notified when this product is available again.</p>
            """;

        var subject = $"Back in stock: {product.Title}";
        await _email.SendAsync(notification.Email, subject, body, cancellationToken);
    }
}
