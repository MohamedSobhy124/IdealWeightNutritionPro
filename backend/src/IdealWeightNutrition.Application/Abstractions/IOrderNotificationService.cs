namespace IdealWeightNutrition.Application.Abstractions;

public interface IOrderNotificationService
{
    Task SendOrderConfirmationAsync(int orderId, CancellationToken cancellationToken = default);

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
