namespace IdealWeightNutrition.Application.Abstractions;

public interface IAdminNotificationService
{
    Task NotifyNewReturnRequestAsync(int returnRequestId, CancellationToken cancellationToken = default);

    Task CheckProductStockLevelsAsync(int productId, CancellationToken cancellationToken = default);

    Task CheckVariantStockLevelsAsync(int variantId, CancellationToken cancellationToken = default);

    /// <summary>An order was paid, but some of its goods had already been sold to someone else.</summary>
    Task NotifyStockShortageAsync(int orderId, CancellationToken cancellationToken = default);

    Task NotifyStockNotificationRequestAsync(
        int productId,
        string customerEmail,
        string? phoneNumber,
        int? variantId,
        CancellationToken cancellationToken = default);

    Task SendLowStockDigestAsync(CancellationToken cancellationToken = default);
}
