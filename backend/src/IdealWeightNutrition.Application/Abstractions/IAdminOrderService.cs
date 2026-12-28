using IdealWeightNutrition.Contracts.Orders;

namespace IdealWeightNutrition.Application.Abstractions;

/// <summary>Staff look at orders. What they do to one is in <see cref="IAdminOrderActionService"/>.</summary>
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
}
