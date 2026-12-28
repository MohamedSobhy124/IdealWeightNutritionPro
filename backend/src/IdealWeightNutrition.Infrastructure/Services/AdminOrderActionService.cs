using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Contracts.Orders;
using IdealWeightNutrition.Contracts.Returns;
using IdealWeightNutrition.Domain.Checkout;
using IdealWeightNutrition.Domain.Constants;
using IdealWeightNutrition.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace IdealWeightNutrition.Infrastructure.Services;

/// <summary>What staff do to one order. <see cref="OrderRules"/> says when each step is allowed.</summary>
internal sealed class AdminOrderActionService : IAdminOrderActionService
{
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
    private readonly ILogger<AdminOrderActionService> _logger;

    public AdminOrderActionService(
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
        ILogger<AdminOrderActionService> logger)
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
        var captureNote = await _gateway.CaptureOnShippingAsync(order, request.Carrier.Trim(), _clock.UtcNow, cancellationToken);
        // The money was taken. From here on nothing stops when the browser is closed.
        cancellationToken = CancellationToken.None;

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
        // The payment is cancelled. From here on nothing stops when the browser is closed.
        cancellationToken = CancellationToken.None;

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
        OrderHeader order,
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
        cancellationToken = CancellationToken.None;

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

        if (!isAdmin && request.UnitPrice != line.Price)
            throw new InvalidOperationException("Only an administrator can change a price.");

        var oldQuantity = line.Count;
        var oldUnitPrice = line.Price;
        var before = OrderAmounts.Of(order);

        line.Count = request.Quantity;
        if (isAdmin)
            line.Price = request.UnitPrice;

        // As at checkout: a promo code never takes more off than the goods cost.
        var goods = order.Details.Sum(d => d.Price * d.Count);
        var discount = Math.Min(before.Discount, goods);
        order.OrderSubtotal = goods;
        order.DiscountAmount = discount > 0 ? discount : null;
        order.OrderTotal = goods - discount + before.Delivery;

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
        OrderHeader order,
        OrderRefund refund,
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
    private async Task<OrderHeader> RequireAllowedAsync(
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
        OrderHeader order,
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

    private async Task<OrderHeader> RequireOrderAsync(
        int orderId,
        CancellationToken cancellationToken)
    {
        var order = await _db.OrderHeaders.FirstOrDefaultAsync(o => o.Id == orderId, cancellationToken);
        if (order is null)
            throw new InvalidOperationException("Order not found.");
        return order;
    }

    private static AdminOrderActionResponse ActionResponse(
        OrderHeader order,
        string message) =>
        new()
        {
            OrderId = order.Id,
            OrderStatus = order.OrderStatus ?? OrderStatuses.Pending,
            PaymentStatus = order.PaymentStatus ?? PaymentStatuses.Pending,
            Message = message
        };
}
