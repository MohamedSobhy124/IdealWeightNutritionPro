using System.Globalization;
using System.Text;
using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Contracts.Orders;
using IdealWeightNutrition.Contracts.Returns;
using IdealWeightNutrition.Domain.Checkout;
using IdealWeightNutrition.Domain.Constants;
using IdealWeightNutrition.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace IdealWeightNutrition.Infrastructure.Services;

internal sealed class AdminOrderService : IAdminOrderService
{
    private const double VatRate = 0.05;

    private readonly AppDbContext _db;
    private readonly IDateTimeProvider _clock;
    private readonly IPaymentService _payments;
    private readonly IOrderNotificationService _orderNotifications;
    private readonly IInventoryService _inventory;
    private readonly IPromoCodeService _promoCodes;
    private readonly IOrderGateway _gateway;
    private readonly IOrderRefundService _refunds;
    private readonly OrderReversal _reversal;
    private readonly OrderAuditTrail _audit;
    private readonly ILogger<AdminOrderService> _logger;

    public AdminOrderService(
        AppDbContext db,
        IDateTimeProvider clock,
        IPaymentService payments,
        IOrderNotificationService orderNotifications,
        IInventoryService inventory,
        IPromoCodeService promoCodes,
        IOrderGateway gateway,
        IOrderRefundService refunds,
        OrderReversal reversal,
        OrderAuditTrail audit,
        ILogger<AdminOrderService> logger)
    {
        _db = db;
        _clock = clock;
        _payments = payments;
        _orderNotifications = orderNotifications;
        _inventory = inventory;
        _promoCodes = promoCodes;
        _gateway = gateway;
        _refunds = refunds;
        _reversal = reversal;
        _audit = audit;
        _logger = logger;
    }

    public async Task<AdminOrderListResponse> ListOrdersAsync(
        AdminOrderQuery query,
        CancellationToken cancellationToken = default)
    {
        var page = Math.Max(1, query.Page);
        var pageSize = Math.Clamp(query.PageSize, 1, 100);

        var filtered = BuildQuery(query);
        var total = await filtered.CountAsync(cancellationToken);

        var descending = ListOrder.Descending(query.Dir);
        var sorted = query.Sort?.ToLowerInvariant() switch
        {
            "id" => filtered.By(o => o.Id, descending),
            "ordertotal" => filtered.By(o => o.OrderTotal, descending).ThenByDescending(o => o.Id),
            _ => filtered.OrderByDescending(o => o.OrderDate).ThenByDescending(o => o.Id)
        };

        var items = await sorted
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(o => new AdminOrderListItemDto
            {
                Id = o.Id,
                OrderDate = o.OrderDate,
                CustomerName = o.Name,
                Email = o.Email,
                OrderStatus = o.OrderStatus ?? OrderStatuses.Pending,
                PaymentStatus = o.PaymentStatus ?? PaymentStatuses.Pending,
                OrderTotal = o.OrderTotal,
                City = o.City,
                IsGuestOrder = o.IsGuestOrder
            })
            .ToListAsync(cancellationToken);

        return new AdminOrderListResponse
        {
            Items = items,
            TotalCount = total,
            Page = page,
            PageSize = pageSize
        };
    }

    public async Task<byte[]> ExportCsvAsync(
        AdminOrderQuery query,
        CancellationToken cancellationToken = default)
    {
        // Only the columns of the file, one row at a time.
        var orders = BuildQuery(query)
            .OrderByDescending(o => o.Id)
            .Select(o => new
            {
                o.Id, o.Name, o.Email, o.PhoneNumber, o.OrderDate, o.PaymentMethod,
                o.OrderSubtotal, o.OrderTotal, o.OrderStatus, o.PaymentStatus
            })
            .AsAsyncEnumerable()
            .WithCancellation(cancellationToken);

        var csv = new StringBuilder();
        csv.AppendLine(
            "Order ID,Customer Name,Email,Phone,Order Date,Payment Method,Total Without VAT,VAT Amount,Total Inc VAT,Total(include delivery),Order Status,Payment Status");

        await foreach (var order in orders)
        {
            var subtotal = order.OrderSubtotal ?? 0;
            var vatAmount = CalculateVat(order.OrderSubtotal, order.OrderTotal);
            var totalWithoutVat = subtotal - vatAmount;

            csv.Append(order.Id).Append(',')
                .Append(CsvText.Cell(order.Name)).Append(',')
                .Append(CsvText.Cell(order.Email ?? string.Empty)).Append(',')
                .Append(CsvText.Cell(order.PhoneNumber)).Append(',')
                .Append(order.OrderDate.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)).Append(',')
                .Append(CsvText.Cell(order.PaymentMethod ?? string.Empty)).Append(',')
                .Append(totalWithoutVat.ToString("F2", CultureInfo.InvariantCulture)).Append(',')
                .Append(vatAmount.ToString("F2", CultureInfo.InvariantCulture)).Append(',')
                .Append(subtotal.ToString("F2", CultureInfo.InvariantCulture)).Append(',')
                .Append(order.OrderTotal.ToString("F2", CultureInfo.InvariantCulture)).Append(',')
                .Append(CsvText.Cell(order.OrderStatus ?? string.Empty)).Append(',')
                .Append(CsvText.Cell(order.PaymentStatus ?? string.Empty))
                .AppendLine();
        }

        return Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray();
    }

    public async Task<byte[]> ExportProductProfitsCsvAsync(
        DateTime? dateFrom,
        DateTime? dateTo,
        CancellationToken cancellationToken = default)
    {
        var successfulPaymentStatuses = new[]
        {
            PaymentStatuses.Paid,
            PaymentStatuses.DelayedPayment,
            "Authorized"
        };

        var ordersQuery = _db.OrderHeaders.AsNoTracking()
            .Where(o => successfulPaymentStatuses.Contains(o.PaymentStatus ?? string.Empty));

        if (dateFrom is not null)
            ordersQuery = ordersQuery.Where(o => o.OrderDate >= dateFrom.Value.Date);

        if (dateTo is not null)
            ordersQuery = ordersQuery.Where(o => o.OrderDate < dateTo.Value.Date.AddDays(1));

        var orderIds = ordersQuery.Select(o => o.Id);

        var csv = new StringBuilder();
        csv.AppendLine(
            "Product ID,Product Title (EN),Product Title (AR),Store Cost,Total Quantity Sold,Total Revenue,Total Cost,Total Profit,Average Selling Price,Profit Per Unit,Profit %,Number of Orders");

        if (!await orderIds.AnyAsync(cancellationToken))
            return Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray();

        var details = await _db.OrderDetails.AsNoTracking()
            .Where(d => orderIds.Contains(d.OrderHeaderId))
            .Join(
                _db.Products.AsNoTracking().Where(p => p.StoreCost != null && p.StoreCost > 0),
                d => d.ProductId,
                p => p.Id,
                (detail, product) => new
                {
                    detail.OrderHeaderId,
                    detail.ProductId,
                    detail.Count,
                    detail.Price,
                    product.Title,
                    product.TitleAr,
                    StoreCost = product.StoreCost!.Value
                })
            .ToListAsync(cancellationToken);

        var productProfits = details
            .GroupBy(x => new { x.ProductId, x.Title, x.TitleAr, x.StoreCost })
            .Select(g =>
            {
                var totalQty = g.Sum(x => x.Count);
                var totalRevenue = g.Sum(x => x.Price * x.Count);
                var totalCost = g.Sum(x => x.StoreCost * x.Count);
                var totalProfit = g.Sum(x => (x.Price - x.StoreCost) * x.Count);
                var avgSelling = totalQty > 0 ? totalRevenue / totalQty : 0;
                var profitPerUnit = totalQty > 0 ? totalProfit / totalQty : 0;
                var profitPct = totalRevenue > 0 ? totalProfit / totalRevenue * 100 : 0;
                return new
                {
                    g.Key.ProductId,
                    g.Key.Title,
                    g.Key.TitleAr,
                    g.Key.StoreCost,
                    TotalQuantitySold = totalQty,
                    TotalRevenue = totalRevenue,
                    TotalCost = totalCost,
                    TotalProfit = totalProfit,
                    AverageSellingPrice = avgSelling,
                    ProfitPerUnit = profitPerUnit,
                    ProfitPercentage = profitPct,
                    OrderCount = g.Select(x => x.OrderHeaderId).Distinct().Count()
                };
            })
            .OrderByDescending(p => p.TotalProfit)
            .ToList();

        foreach (var profit in productProfits)
        {
            csv.Append(profit.ProductId).Append(',')
                .Append(CsvText.Cell(profit.Title)).Append(',')
                .Append(CsvText.Cell(profit.TitleAr)).Append(',')
                .Append(profit.StoreCost.ToString("F2", CultureInfo.InvariantCulture)).Append(',')
                .Append(profit.TotalQuantitySold).Append(',')
                .Append(profit.TotalRevenue.ToString("F2", CultureInfo.InvariantCulture)).Append(',')
                .Append(profit.TotalCost.ToString("F2", CultureInfo.InvariantCulture)).Append(',')
                .Append(profit.TotalProfit.ToString("F2", CultureInfo.InvariantCulture)).Append(',')
                .Append(profit.AverageSellingPrice.ToString("F2", CultureInfo.InvariantCulture)).Append(',')
                .Append(profit.ProfitPerUnit.ToString("F2", CultureInfo.InvariantCulture)).Append(',')
                .Append(profit.ProfitPercentage.ToString("F2", CultureInfo.InvariantCulture)).Append(',')
                .Append(profit.OrderCount)
                .AppendLine();
        }

        csv.AppendLine();
        csv.AppendLine("SUMMARY");
        csv.AppendLine($"Total Products,{productProfits.Count}");
        csv.AppendLine($"Total Quantity Sold,{productProfits.Sum(p => p.TotalQuantitySold)}");
        csv.AppendLine($"Total Revenue,{productProfits.Sum(p => p.TotalRevenue).ToString("F2", CultureInfo.InvariantCulture)}");
        csv.AppendLine($"Total Cost,{productProfits.Sum(p => p.TotalCost).ToString("F2", CultureInfo.InvariantCulture)}");
        csv.AppendLine($"Total Profit,{productProfits.Sum(p => p.TotalProfit).ToString("F2", CultureInfo.InvariantCulture)}");
        csv.AppendLine($"Total Orders,{await orderIds.CountAsync(cancellationToken)}");

        return Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray();
    }

    public async Task<AdminOrderStatisticsDto> GetStatisticsAsync(CancellationToken cancellationToken = default)
    {
        // Grouped in SQL instead of loading the status of every order ever placed.
        var counts = await _db.OrderHeaders.AsNoTracking()
            .GroupBy(o => o.OrderStatus == null || o.OrderStatus == "" ? OrderStatuses.Pending : o.OrderStatus)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);
        int Count(string[] group) => counts.Where(c => group.Contains(c.Status)).Sum(c => c.Count);

        return new AdminOrderStatisticsDto
        {
            All = counts.Sum(c => c.Count),
            ReadyToProcess = await _db.ReadyToProcess().CountAsync(cancellationToken),
            Pending = Count(OrderGroups.Pending),
            Approved = Count(OrderGroups.Paid),
            Processing = Count(OrderGroups.Processing),
            Shipped = Count(OrderGroups.Shipped),
            Delivered = Count(OrderGroups.Delivered),
            Cancelled = Count(OrderGroups.Cancelled),
            Returned = Count(OrderGroups.Returned)
        };
    }

    public async Task<IReadOnlyList<AdminOrderAuditLogDto>> GetAuditLogsAsync(
        int orderId,
        CancellationToken cancellationToken = default) =>
        await _db.OrderAuditLogs.AsNoTracking()
            .Where(l => l.OrderHeaderId == orderId && !l.IsDeleted)
            .OrderByDescending(l => l.ActionDate)
            .Select(l => new AdminOrderAuditLogDto
            {
                Id = l.Id,
                OrderHeaderId = l.OrderHeaderId,
                Action = l.Action,
                ActionDetails = l.ActionDetails,
                PerformedByUserId = l.PerformedByUserId,
                PerformedByUserEmail = l.PerformedByUserEmail,
                OldOrderStatus = l.OldOrderStatus,
                NewOrderStatus = l.NewOrderStatus,
                OldPaymentStatus = l.OldPaymentStatus,
                NewPaymentStatus = l.NewPaymentStatus,
                ActionDate = l.ActionDate,
                IpAddress = l.IpAddress,
                UserAgent = l.UserAgent
            })
            .ToListAsync(cancellationToken);

    private IQueryable<Domain.Checkout.OrderHeader> BuildQuery(AdminOrderQuery query)
    {
        var status = query.Status?.Trim();
        var q = (status == OrderGroups.ReadyFilter ? _db.ReadyToProcess() : _db.OrderHeaders).AsNoTracking();

        if (!string.IsNullOrEmpty(status)
            && status != OrderGroups.ReadyFilter
            && !string.Equals(status, "all", StringComparison.OrdinalIgnoreCase))
        {
            q = q.Where(OrderGroups.HasStatus(status));
        }

        // Orders without a payment status are shown as Pending, so the filter finds them too.
        if (query.PaymentStatus == PaymentStatuses.Pending)
            q = q.Where(o => o.PaymentStatus == null || o.PaymentStatus == "" || o.PaymentStatus == PaymentStatuses.Pending);
        else if (!string.IsNullOrWhiteSpace(query.PaymentStatus))
            q = q.Where(o => o.PaymentStatus == query.PaymentStatus);

        if (!string.IsNullOrWhiteSpace(query.PaymentMethod))
            q = q.Where(o => o.PaymentMethod == query.PaymentMethod);

        if (query.DateFrom is not null)
            q = q.Where(o => o.OrderDate >= query.DateFrom.Value.Date);

        if (query.DateTo is not null)
        {
            var end = query.DateTo.Value.Date.AddDays(1);
            q = q.Where(o => o.OrderDate < end);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.Trim().ToLowerInvariant();
            var isAmount = AmountSearch.TryParse(term, out var from, out var to);
            q = q.Where(o =>
                o.Id.ToString().Contains(term)
                || (o.Name != null && o.Name.ToLower().Contains(term))
                || (o.Email != null && o.Email.ToLower().Contains(term))
                || (o.PhoneNumber != null && o.PhoneNumber.Contains(term))
                || (o.OrderStatus != null && o.OrderStatus.ToLower().Contains(term))
                || (o.PaymentStatus != null && o.PaymentStatus.ToLower().Contains(term))
                || (o.PaymentMethod != null && o.PaymentMethod.ToLower().Contains(term))
                || (isAmount && o.OrderTotal >= from && o.OrderTotal < to));
        }

        return q;
    }

    private static double CalculateVat(double? orderSubtotal, double orderTotal)
    {
        if (orderSubtotal is > 0)
            return orderSubtotal.Value * (VatRate / (1 + VatRate));

        return orderTotal * (VatRate / (1 + VatRate));
    }

    public async Task<AdminOrderDetailDto?> GetOrderAsync(int orderId, bool isAdmin, CancellationToken cancellationToken = default)
    {
        var order = await _db.OrderHeaders
            .AsNoTracking()
            .Include(o => o.Details)
            .FirstOrDefaultAsync(o => o.Id == orderId, cancellationToken);

        return order is null ? null : await MapOrderAsync(order, isAdmin, cancellationToken);
    }

    public async Task<AdminOrderActionResponse> StartProcessingAsync(
        int orderId,
        CancellationToken cancellationToken = default)
    {
        var order = await RequireAllowedAsync(orderId, OrderActions.StartProcessing, cancellationToken);
        var oldStatus = order.OrderStatus;

        await MoveAsync(order, OrderStatuses.Processing, order.PaymentStatus, cancellationToken);
        await _audit.LogAsync(order.Id, "Start Processing", oldOrderStatus: oldStatus, newOrderStatus: order.OrderStatus, cancellationToken: cancellationToken);

        return ActionResponse(order, "Order marked as processing.");
    }

    public async Task<AdminOrderActionResponse> ShipOrderAsync(
        int orderId,
        ShipOrderRequest request,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.Carrier))
            throw new InvalidOperationException("Carrier is required.");
        if (string.IsNullOrWhiteSpace(request.TrackingNumber))
            throw new InvalidOperationException("Tracking number is required.");

        var order = await RequireAllowedAsync(orderId, OrderActions.Ship, cancellationToken);
        var now = _clock.Now;
        var oldStatus = order.OrderStatus;

        // Done before changing anything, so a failed capture leaves the order unshipped.
        var captureNote = await _gateway.CaptureOnShippingAsync(order, request.Carrier.Trim(), now, cancellationToken);

        await MoveAsync(order, OrderStatuses.Shipped, order.PaymentStatus, cancellationToken);
        order.Carrier = request.Carrier.Trim();
        order.TrackingNumber = request.TrackingNumber.Trim();
        order.ShippingDate = now;

        if (order.PaymentStatus == PaymentStatuses.DelayedPayment)
            order.PaymentDueDate = now.AddDays(30);

        await _db.SaveChangesAsync(cancellationToken);
        await _audit.LogAsync(
            order.Id,
            "Ship Order",
            actionDetails: $"Carrier: {order.Carrier}, Tracking: {order.TrackingNumber}" + (captureNote is null ? "" : $". {captureNote}"),
            oldOrderStatus: oldStatus,
            newOrderStatus: order.OrderStatus,
            cancellationToken: cancellationToken);

        return ActionResponse(order, "Order marked as shipped.");
    }

    public async Task<AdminOrderActionResponse> MarkDeliveredAsync(
        int orderId,
        DeliverOrderRequest request,
        CancellationToken cancellationToken = default)
    {
        var order = await RequireAllowedAsync(orderId, OrderActions.Deliver, cancellationToken);
        var oldStatus = order.OrderStatus;

        var oldPaymentStatus = order.PaymentStatus;
        // The courier hands the parcel over against the cash, so delivered means paid unless staff say otherwise.
        var collectsCash = request.CashCollected && OrderRules.AwaitsCash(order.PaymentMethod, oldPaymentStatus);

        await MoveAsync(
            order, OrderStatuses.Delivered, collectsCash ? PaymentStatuses.Paid : oldPaymentStatus, cancellationToken);
        order.DeliveredDate = _clock.Now;
        if (collectsCash)
            order.PaymentDate = _clock.Now;
        await _db.SaveChangesAsync(cancellationToken);

        await _audit.LogAsync(
            order.Id,
            "Mark Delivered",
            actionDetails: collectsCash ? $"Cash collected: AED {order.OrderTotal:F2}" : null,
            oldOrderStatus: oldStatus,
            newOrderStatus: order.OrderStatus,
            oldPaymentStatus: oldPaymentStatus,
            newPaymentStatus: order.PaymentStatus,
            cancellationToken: cancellationToken);

        try
        {
            await _orderNotifications.SendOrderDeliveredAsync(order.Id, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to send delivery notification for order #{OrderId}", order.Id);
        }

        return ActionResponse(order, "Order marked as delivered.");
    }

    public async Task<AdminOrderActionResponse> CollectCashAsync(
        int orderId,
        CancellationToken cancellationToken = default)
    {
        var order = await RequireAllowedAsync(orderId, OrderActions.CollectCash, cancellationToken);
        var oldPaymentStatus = order.PaymentStatus;

        await MoveAsync(order, order.OrderStatus!, PaymentStatuses.Paid, cancellationToken);
        order.PaymentDate = _clock.Now;
        await _db.SaveChangesAsync(cancellationToken);

        await _audit.LogAsync(
            order.Id,
            "Cash Collected",
            actionDetails: $"Amount: AED {order.OrderTotal:F2}",
            oldPaymentStatus: oldPaymentStatus,
            newPaymentStatus: order.PaymentStatus,
            cancellationToken: cancellationToken);

        return ActionResponse(order, "Cash recorded as collected.");
    }

    public async Task<AdminOrderActionResponse> CancelOrderAsync(
        int orderId,
        CancellationToken cancellationToken = default)
    {
        var order = await RequireAllowedAsync(orderId, OrderActions.Cancel, cancellationToken);
        var oldOrderStatus = order.OrderStatus;
        var oldPaymentStatus = order.PaymentStatus;

        var gatewayNote = await CancelAtGatewayAsync(order, cancellationToken);

        await MoveAsync(order, OrderStatuses.Cancelled, PaymentStatuses.Cancelled, cancellationToken);

        if (OrderRules.HoldsStock(order.StockTaken, order.PaymentMethod, oldPaymentStatus))
            await _reversal.RestoreStockAsync(order, cancellationToken);

        // The order was never fulfilled, so its promo use no longer counts.
        await _reversal.ReleasePromoUsageAsync(order, cancellationToken);

        await _audit.LogAsync(
            order.Id,
            "Cancel Order",
            actionDetails: gatewayNote,
            oldOrderStatus: oldOrderStatus,
            newOrderStatus: order.OrderStatus,
            oldPaymentStatus: oldPaymentStatus,
            newPaymentStatus: order.PaymentStatus,
            cancellationToken: cancellationToken);

        return ActionResponse(order, "Order cancelled.");
    }

    /// <summary>
    /// Online orders are cancelled/voided at the gateway first. If the customer's money is held
    /// (authorised/paid) a gateway failure blocks the cancel, so it can never be left authorised
    /// on the customer's card; unpaid sessions are best-effort.
    /// </summary>
    private async Task<string?> CancelAtGatewayAsync(
        Domain.Checkout.OrderHeader order,
        CancellationToken cancellationToken)
    {
        if (!OrderRules.IsOnlineMethod(order.PaymentMethod))
            return null;

        var gateway = await _gateway.CancelAsync(order, cancellationToken);
        if (!gateway.Ok)
        {
            if (gateway.Blocking || OrderRules.IsPaymentSettled(order.PaymentStatus))
                throw new InvalidOperationException(gateway.Message);

            _logger.LogWarning(
                "Gateway cancel skipped for unpaid order #{OrderId} ({Method}): {Message}",
                order.Id, order.PaymentMethod, gateway.Message);
        }

        return gateway.Message;
    }

    public async Task<AdminOrderActionResponse> RecheckPaymentStatusAsync(
        int orderId,
        CancellationToken cancellationToken = default)
    {
        var order = await RequireOrderAsync(orderId, cancellationToken);
        if (order.PaymentMethod is not (PaymentMethods.Geidea or PaymentMethods.Tamara or PaymentMethods.Tabby))
            throw new InvalidOperationException("Payment recheck is only available for online payment orders.");

        var oldOrderStatus = order.OrderStatus;
        var oldPaymentStatus = order.PaymentStatus;
        var completed = await _payments.CompleteAsync(orderId, order.ApplicationUserId, null, cancellationToken);
        await _audit.LogAsync(
            order.Id,
            "Recheck Payment Status",
            actionDetails: completed.Message,
            oldOrderStatus: oldOrderStatus,
            newOrderStatus: completed.OrderStatus,
            oldPaymentStatus: oldPaymentStatus,
            newPaymentStatus: completed.PaymentStatus,
            cancellationToken: cancellationToken);

        order = await RequireOrderAsync(orderId, cancellationToken);
        return ActionResponse(order, completed.Message ?? "Payment status rechecked.");
    }

    public async Task<AdminOrderActionResponse> ForceCompleteAsync(
        int orderId,
        ForceOrderActionRequest request,
        CancellationToken cancellationToken = default)
    {
        var order = await RequireAllowedAsync(orderId, OrderActions.ForceComplete, cancellationToken);
        var oldOrderStatus = order.OrderStatus;
        var oldPaymentStatus = order.PaymentStatus;
        var holdsStock = OrderRules.HoldsStock(order.StockTaken, order.PaymentMethod, oldPaymentStatus);

        // Marking the order paid also takes its stock and promo use, as a confirmed payment would.
        // Cash and already paid orders recorded their promo use before.
        var recordsPromo = order.PaymentMethod != PaymentMethods.Cod && !OrderRules.IsPaymentSettled(oldPaymentStatus);
        await using (var transaction = await _db.Database.BeginTransactionAsync(cancellationToken))
        {
            await MoveAsync(
                order,
                OrderStatuses.Delivered,
                OrderRules.IsPaymentSettled(oldPaymentStatus) ? oldPaymentStatus : PaymentStatuses.Paid,
                cancellationToken);

            if (order.ShippingDate == DateTime.MinValue)
                order.ShippingDate = _clock.Now;
            order.DeliveredDate = _clock.Now;
            // Marked paid just now, so it counts in today's revenue.
            if (!OrderRules.IsPaymentSettled(oldPaymentStatus))
                order.PaymentDate = _clock.Now;
            await _db.SaveChangesAsync(cancellationToken);

            if (!holdsStock)
                await _inventory.DeductStockForOrderAsync(order.Id, cancellationToken);
            if (recordsPromo && order.PromoCodeId is > 0)
            {
                await _promoCodes.RecordUsageAsync(
                    order.PromoCodeId.Value,
                    PromoUse.ForOrder(order.Id),
                    new PromoCustomer(order.ApplicationUserId, order.Email),
                    cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
        }

        await _inventory.SendStockAlertsAsync(cancellationToken);

        await _audit.LogAsync(
            order.Id,
            "Force Complete Order",
            actionDetails: string.IsNullOrWhiteSpace(request.Reason) ? "No reason provided." : $"Reason: {request.Reason.Trim()}",
            oldOrderStatus: oldOrderStatus,
            newOrderStatus: order.OrderStatus,
            oldPaymentStatus: oldPaymentStatus,
            newPaymentStatus: order.PaymentStatus,
            cancellationToken: cancellationToken);

        return ActionResponse(order, "Order force-completed.");
    }

    public async Task<AdminOrderActionResponse> ForceCancelAsync(
        int orderId,
        ForceOrderActionRequest request,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.Reason))
            throw new InvalidOperationException("Enter a reason for the forced cancel.");

        var order = await RequireAllowedAsync(orderId, OrderActions.ForceCancel, cancellationToken);
        var oldOrderStatus = order.OrderStatus;
        var oldPaymentStatus = order.PaymentStatus;

        // The customer may still have the payment page open: close it, so a late payment is not lost.
        var gatewayNote = oldPaymentStatus == PaymentStatuses.Refunded
            ? null
            : await CancelAtGatewayAsync(order, cancellationToken);

        await MoveAsync(
            order,
            OrderStatuses.Cancelled,
            oldPaymentStatus == PaymentStatuses.Refunded ? oldPaymentStatus : PaymentStatuses.Cancelled,
            cancellationToken);

        // Give stock and the promo use back only when the goods never left the building.
        if (OrderRules.IsBeforeShipping(oldOrderStatus))
        {
            if (OrderRules.HoldsStock(order.StockTaken, order.PaymentMethod, oldPaymentStatus))
                await _reversal.RestoreStockAsync(order, cancellationToken);
            await _reversal.ReleasePromoUsageAsync(order, cancellationToken);
        }

        await _audit.LogAsync(
            order.Id,
            "Force Cancel Order",
            actionDetails: $"Reason: {request.Reason.Trim()}" + (string.IsNullOrEmpty(gatewayNote) ? "" : $" ({gatewayNote})"),
            oldOrderStatus: oldOrderStatus,
            newOrderStatus: order.OrderStatus,
            oldPaymentStatus: oldPaymentStatus,
            newPaymentStatus: order.PaymentStatus,
            cancellationToken: cancellationToken);

        return ActionResponse(order, "Order force-cancelled.");
    }

    public async Task<AdminOrderActionResponse> UpdateOrderDetailsAsync(
        int orderId,
        UpdateOrderDetailsRequest request,
        CancellationToken cancellationToken = default)
    {
        var name = request.Name?.Trim();
        var phone = request.PhoneNumber?.Trim();
        var street = request.StreetAddress?.Trim();
        var city = request.City?.Trim();

        if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(phone)
            || string.IsNullOrEmpty(street) || string.IsNullOrEmpty(city))
            throw new InvalidOperationException("Name, phone, street address and city are required.");

        var order = await RequireOrderAsync(orderId, cancellationToken);

        if (order.OrderStatus == OrderStatuses.Cancelled)
            throw new InvalidOperationException("Cancelled orders cannot be edited.");

        // Only record which fields changed, not their (personal) values.
        var changed = new List<string>();
        void Apply(string label, string? current, string? next, Action<string?> set)
        {
            if (string.Equals(current ?? string.Empty, next ?? string.Empty, StringComparison.Ordinal))
                return;
            set(next);
            changed.Add(label);
        }

        var area = string.IsNullOrWhiteSpace(request.Area) ? null : request.Area.Trim();
        var carrier = string.IsNullOrWhiteSpace(request.Carrier) ? order.Carrier : request.Carrier.Trim();
        var tracking = string.IsNullOrWhiteSpace(request.TrackingNumber) ? order.TrackingNumber : request.TrackingNumber.Trim();

        Apply("name", order.Name, name, v => order.Name = v!);
        Apply("phone", order.PhoneNumber, phone, v => order.PhoneNumber = v!);
        Apply("street address", order.StreetAddress, street, v => order.StreetAddress = v!);
        Apply("city", order.City, city, v => order.City = v!);
        Apply("area", order.Area, area, v => order.Area = v);
        Apply("carrier", order.Carrier, carrier, v => order.Carrier = v);
        Apply("tracking number", order.TrackingNumber, tracking, v => order.TrackingNumber = v);

        if (changed.Count == 0)
            return ActionResponse(order, "No changes to save.");

        await _db.SaveChangesAsync(cancellationToken);
        await _audit.LogAsync(
            order.Id,
            "Update Order Details",
            actionDetails: "Changed: " + string.Join(", ", changed),
            oldOrderStatus: order.OrderStatus,
            newOrderStatus: order.OrderStatus,
            oldPaymentStatus: order.PaymentStatus,
            newPaymentStatus: order.PaymentStatus,
            cancellationToken: cancellationToken);

        return ActionResponse(order, "Order details updated.");
    }

    public async Task<AdminOrderActionResponse> UpdateOrderLineAsync(
        int orderId,
        UpdateOrderLineRequest request,
        bool isAdmin,
        CancellationToken cancellationToken = default)
    {
        if (request.Quantity <= 0)
            throw new InvalidOperationException("Quantity must be greater than zero.");
        if (request.UnitPrice < 0)
            throw new InvalidOperationException("Unit price cannot be negative.");

        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        await _db.LockOrderAsync(orderId, cancellationToken);
        var order = await RequireAllowedAsync(orderId, OrderActions.EditItems, cancellationToken);
        await _db.Entry(order).Collection(o => o.Details).LoadAsync(cancellationToken);

        var line = order.Details.FirstOrDefault(d => d.Id == request.OrderDetailId)
            ?? throw new InvalidOperationException("Order line not found.");

        if (!isAdmin && Math.Abs(request.UnitPrice - line.Price) > 0.005)
            throw new InvalidOperationException("Only an administrator can change a price.");

        var oldQuantity = line.Count;
        var oldUnitPrice = line.Price;
        var oldSubtotal = order.OrderSubtotal ?? order.Details.Sum(d => d.Price * d.Count);
        var discount = order.DiscountAmount ?? 0d;
        var shipping = Math.Max(0, order.OrderTotal - oldSubtotal + discount);

        line.Count = request.Quantity;
        if (isAdmin)
            line.Price = request.UnitPrice;

        var newSubtotal = order.Details.Sum(d => d.Price * d.Count);
        order.OrderSubtotal = newSubtotal;
        order.OrderTotal = Math.Max(0, newSubtotal - discount + shipping);

        await _db.SaveChangesAsync(cancellationToken);

        // The order already holds stock, so a new quantity moves the difference.
        if (OrderRules.HoldsStock(order.StockTaken, order.PaymentMethod, order.PaymentStatus))
            await _inventory.AdjustStockForLineAsync(line.Id, line.Count - oldQuantity, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        await _inventory.SendStockAlertsAsync(cancellationToken);
        await _audit.LogAsync(
            order.Id,
            "Update Order Line",
            actionDetails:
            $"Line #{line.Id}: qty {oldQuantity} -> {line.Count}, price {oldUnitPrice:F2} -> {line.Price:F2}.",
            oldOrderStatus: order.OrderStatus,
            newOrderStatus: order.OrderStatus,
            oldPaymentStatus: order.PaymentStatus,
            newPaymentStatus: order.PaymentStatus,
            cancellationToken: cancellationToken);

        return ActionResponse(order, "Order line updated.");
    }

    public async Task<RefundOrderResponse> RefundOrderAsync(
        int orderId,
        RefundOrderRequest request,
        CancellationToken cancellationToken = default)
    {
        var refund = await _refunds.RefundAsync(
            orderId,
            new RefundCommand(request.RefundAmount)
            {
                Reason = request.Reason,
                RecordOnly = request.RecordOnly,
                Reference = request.Reference,
                Restock = request.Restock,
                RequestKey = request.RequestKey
            },
            cancellationToken);

        return RefundResponse(await RequireOrderAsync(orderId, cancellationToken), refund, "Refund processed successfully.");
    }

    public async Task<RefundOrderResponse> ResolveRefundAsync(
        int orderId,
        int refundId,
        ResolveRefundRequest request,
        CancellationToken cancellationToken = default)
    {
        var refund = await _refunds.ResolveAsync(orderId, refundId, request.WasSent, request.Reference, cancellationToken);
        return RefundResponse(
            await RequireOrderAsync(orderId, cancellationToken),
            refund,
            request.WasSent ? "Refund confirmed." : "Refund marked as not sent. You can try again.");
    }

    private static RefundOrderResponse RefundResponse(
        Domain.Checkout.OrderHeader order,
        Domain.Checkout.OrderRefund refund,
        string message) =>
        new()
        {
            OrderId = order.Id,
            OrderStatus = order.OrderStatus ?? OrderStatuses.Pending,
            PaymentStatus = order.PaymentStatus ?? PaymentStatuses.Pending,
            RefundAmount = refund.Amount,
            GatewayRefundId = refund.GatewayRefundId,
            Message = message
        };

    /// <summary>Loads the order and refuses when <see cref="OrderRules"/> does not allow the step.</summary>
    private async Task<Domain.Checkout.OrderHeader> RequireAllowedAsync(
        int orderId,
        string action,
        CancellationToken cancellationToken)
    {
        var order = await RequireOrderAsync(orderId, cancellationToken);
        var refunds = await _refunds.GetSummaryAsync(order, cancellationToken);
        if (OrderRules.BlockReason(action, refunds.StateOf(order)) is { } reason)
            throw new InvalidOperationException(reason);
        return order;
    }

    /// <summary>
    /// Changes the statuses only if nobody changed them since the order was read, so two people (or a
    /// payment arriving at the same moment) cannot both act and, for example, give stock back twice.
    /// </summary>
    private async Task MoveAsync(
        Domain.Checkout.OrderHeader order,
        string orderStatus,
        string? paymentStatus,
        CancellationToken cancellationToken)
    {
        var fromOrder = order.OrderStatus;
        var fromPayment = order.PaymentStatus;
        var moved = await _db.OrderHeaders
            .Where(o => o.Id == order.Id && o.OrderStatus == fromOrder && o.PaymentStatus == fromPayment)
            .ExecuteUpdateAsync(s => s
                .SetProperty(o => o.OrderStatus, orderStatus)
                .SetProperty(o => o.PaymentStatus, paymentStatus),
                cancellationToken);

        await _db.Entry(order).ReloadAsync(cancellationToken);
        if (moved == 0)
            throw new InvalidOperationException("This order was changed a moment ago. Reload the page and check it.");
    }

    private async Task<Domain.Checkout.OrderHeader> RequireOrderAsync(
        int orderId,
        CancellationToken cancellationToken)
    {
        var order = await _db.OrderHeaders.FirstOrDefaultAsync(o => o.Id == orderId, cancellationToken);
        if (order is null)
            throw new InvalidOperationException("Order not found.");
        return order;
    }

    private static AdminOrderActionResponse ActionResponse(
        Domain.Checkout.OrderHeader order,
        string message) =>
        new()
        {
            OrderId = order.Id,
            OrderStatus = order.OrderStatus ?? OrderStatuses.Pending,
            PaymentStatus = order.PaymentStatus ?? PaymentStatuses.Pending,
            Message = message
        };

    private async Task<AdminOrderDetailDto> MapOrderAsync(
        Domain.Checkout.OrderHeader order,
        bool isAdmin,
        CancellationToken cancellationToken)
    {
        var names = await _db.NameLinesAsync(order.Details.ToList(), cancellationToken);

        var items = order.Details.Select(d =>
        {
            var name = names[d.Id];
            return new OrderLineDto
            {
                OrderDetailId = d.Id,
                ProductId = d.ProductId,
                ProductVariantId = d.ProductVariantId,
                Title = name.Title,
                VariantName = name.VariantName,
                VariantNameAr = name.VariantNameAr,
                ComboName = name.ComboName,
                ComboNameAr = name.ComboNameAr,
                Contents = name.Contents,
                Slug = name.Slug,
                Quantity = d.Count,
                UnitPrice = d.Price,
                LineTotal = d.Price * d.Count,
                StockShort = d.StockShort
            };
        }).ToList();

        var subtotal = order.OrderSubtotal ?? items.Sum(i => i.LineTotal);
        var shipping = Math.Max(0, order.OrderTotal - subtotal + (order.DiscountAmount ?? 0));
        var shippingDate = order.ShippingDate == DateTime.MinValue ? (DateTime?)null : order.ShippingDate;
        var refunds = await _refunds.GetSummaryAsync(order, cancellationToken);

        return new AdminOrderDetailDto
        {
            Id = order.Id,
            OrderDate = order.OrderDate,
            ShippingDate = shippingDate,
            OrderStatus = order.OrderStatus ?? OrderStatuses.Pending,
            PaymentStatus = order.PaymentStatus ?? PaymentStatuses.Pending,
            PaymentMethod = order.PaymentMethod,
            OrderTotal = order.OrderTotal,
            OrderSubtotal = subtotal,
            DiscountAmount = order.DiscountAmount,
            PromoCodeText = order.PromoCodeText,
            Shipping = shipping,
            Name = order.Name,
            Email = order.Email,
            PhoneNumber = order.PhoneNumber,
            StreetAddress = order.StreetAddress,
            City = order.City,
            Area = order.Area,
            TrackingNumber = order.TrackingNumber,
            Carrier = order.Carrier,
            IsGuestOrder = order.IsGuestOrder,
            Items = items,
            AllowedActions = OrderRules.Allowed(refunds.StateOf(order), isAdmin),
            RefundedAmount = refunds.Refunded,
            RefundableAmount = refunds.Refundable,
            CanSendRefund = _gateway.CanRefund(order),
            PaymentUnconfirmedSince = order.PaymentStatus == PaymentStatuses.Pending ? order.PaymentCheckAlertAt : null,
            AskRestock = !OrderRules.IsBeforeShipping(order.OrderStatus),
            Refunds = refunds.Items.Select(r => new OrderRefundDto
            {
                Id = r.Id,
                Amount = r.Amount,
                Status = _refunds.IsStuck(r) ? Domain.Checkout.OrderRefundStatuses.NeedsCheck : r.Status,
                RecordedOnly = r.RecordedOnly,
                ReturnRequestId = r.ReturnRequestId,
                GatewayRefundId = r.GatewayRefundId,
                Reason = r.Reason,
                Note = r.Note,
                CreatedByEmail = r.CreatedByEmail,
                CreatedAt = r.CreatedAt
            }).ToList()
        };
    }
}
