namespace IdealWeightNutrition.Application.Abstractions;

public interface IOrderNotificationService
{
    /// <summary>
    /// For the moment an order is certain: placed with cash on delivery or on account, or paid online.
    /// Tells staff, and confirms it to the customer. Never throws: the order stands without the messages.
    /// </summary>
    Task AnnounceOrderAsync(int orderId, CancellationToken cancellationToken = default);

    /// <summary>Tells staff about a service that is paid for, or free. Never throws.</summary>
    Task AnnounceServicePurchaseAsync(int purchaseId, CancellationToken cancellationToken = default);

    /// <summary>The link to an order again, because the customer asked. It says what the order's state is.</summary>
    Task SendOrderLinkAsync(int orderId, CancellationToken cancellationToken = default);

    Task SendOrderDeliveredAsync(int orderId, CancellationToken cancellationToken = default);

    Task<byte[]?> GenerateInvoicePdfAsync(
        int orderId,
        string? userId,
        string? accessToken,
        CancellationToken cancellationToken = default);

    /// <summary>Invoice for any order; callers must already be authorised as staff.</summary>
    Task<byte[]?> GenerateInvoicePdfForAdminAsync(
        int orderId,
        CancellationToken cancellationToken = default);
}
