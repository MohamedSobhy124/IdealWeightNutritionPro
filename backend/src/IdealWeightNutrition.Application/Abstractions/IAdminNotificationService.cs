namespace IdealWeightNutrition.Application.Abstractions;

/// <summary>A payment past its time limit that the gateway neither confirms nor refuses.</summary>
public sealed record UnconfirmedPayment(int Id, bool IsService, string Method, string Reason);

public interface IAdminNotificationService
{
    Task NotifyNewReturnRequestAsync(int returnRequestId, CancellationToken cancellationToken = default);

    Task CheckProductStockLevelsAsync(int productId, CancellationToken cancellationToken = default);

    Task CheckVariantStockLevelsAsync(int variantId, CancellationToken cancellationToken = default);

    /// <summary>An order was paid, but some of its goods had already been sold to someone else.</summary>
    Task NotifyStockShortageAsync(int orderId, CancellationToken cancellationToken = default);

    /// <summary>A customer paid for an order that staff had cancelled: it needs a refund.</summary>
    Task NotifyLatePaymentAsync(int orderId, CancellationToken cancellationToken = default);

    /// <summary>These orders and service purchases stay open until the gateway answers or staff decide.</summary>
    Task NotifyUnconfirmedPaymentsAsync(IReadOnlyList<UnconfirmedPayment> payments, CancellationToken cancellationToken = default);

    Task NotifyStockNotificationRequestAsync(
        int productId,
        string customerEmail,
        string? phoneNumber,
        int? variantId,
        CancellationToken cancellationToken = default);

    Task SendLowStockDigestAsync(CancellationToken cancellationToken = default);
}
