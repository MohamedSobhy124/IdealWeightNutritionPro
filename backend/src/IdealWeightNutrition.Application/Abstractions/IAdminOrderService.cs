using IdealWeightNutrition.Contracts.Orders;
using IdealWeightNutrition.Contracts.Returns;

namespace IdealWeightNutrition.Application.Abstractions;

public interface IAdminOrderService
{
    Task<AdminOrderListResponse> ListOrdersAsync(
        AdminOrderQuery query,
        CancellationToken cancellationToken = default);

    Task<byte[]> ExportCsvAsync(
        AdminOrderQuery query,
        CancellationToken cancellationToken = default);

    Task<byte[]> ExportProductProfitsCsvAsync(
        DateTime? dateFrom,
        DateTime? dateTo,
        CancellationToken cancellationToken = default);

    Task<AdminOrderStatisticsDto> GetStatisticsAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<AdminOrderAuditLogDto>> GetAuditLogsAsync(
        int orderId,
        CancellationToken cancellationToken = default);

    /// <summary>The steps it lists as allowed are those for this member of staff.</summary>
    Task<AdminOrderDetailDto?> GetOrderAsync(int orderId, bool isAdmin, CancellationToken cancellationToken = default);

    Task<AdminOrderActionResponse> StartProcessingAsync(int orderId, CancellationToken cancellationToken = default);

    Task<AdminOrderActionResponse> ShipOrderAsync(
        int orderId,
        ShipOrderRequest request,
        CancellationToken cancellationToken = default);

    Task<AdminOrderActionResponse> MarkDeliveredAsync(int orderId, DeliverOrderRequest request, CancellationToken cancellationToken = default);

    /// <summary>Records that the cash of a cash on delivery order was received.</summary>
    Task<AdminOrderActionResponse> CollectCashAsync(int orderId, CancellationToken cancellationToken = default);

    Task<AdminOrderActionResponse> CancelOrderAsync(int orderId, CancellationToken cancellationToken = default);

    Task<AdminOrderActionResponse> RecheckPaymentStatusAsync(int orderId, CancellationToken cancellationToken = default);

    Task<AdminOrderActionResponse> ForceCompleteAsync(
        int orderId,
        ForceOrderActionRequest request,
        CancellationToken cancellationToken = default);

    Task<AdminOrderActionResponse> ForceCancelAsync(
        int orderId,
        ForceOrderActionRequest request,
        CancellationToken cancellationToken = default);

    Task<AdminOrderActionResponse> UpdateOrderDetailsAsync(
        int orderId,
        UpdateOrderDetailsRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>Employees may change the quantity; only an administrator may change the price.</summary>
    Task<AdminOrderActionResponse> UpdateOrderLineAsync(
        int orderId,
        UpdateOrderLineRequest request,
        bool isAdmin,
        CancellationToken cancellationToken = default);

    Task<RefundOrderResponse> RefundOrderAsync(
        int orderId,
        RefundOrderRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>Staff checked the gateway portal: records whether an unclear refund was really sent.</summary>
    Task<RefundOrderResponse> ResolveRefundAsync(
        int orderId,
        int refundId,
        ResolveRefundRequest request,
        CancellationToken cancellationToken = default);
}
