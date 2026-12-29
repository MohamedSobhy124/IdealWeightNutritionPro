using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Domain.Checkout;
using IdealWeightNutrition.Domain.Constants;
using IdealWeightNutrition.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace IdealWeightNutrition.Infrastructure.Payments;

/// <summary>Closes an order that was waiting for its payment: paid or cancelled, and only once.</summary>
internal sealed class OrderSettlement
{
    private readonly AppDbContext _db;
    private readonly ICartService _cart;
    private readonly IInventoryService _inventory;
    private readonly IPromoCodeService _promoCodes;
    private readonly IOrderNotificationService _notifications;
    private readonly IAdminNotificationService _adminNotifications;
    private readonly IDateTimeProvider _clock;
    private readonly ILogger<OrderSettlement> _logger;

    public OrderSettlement(
        AppDbContext db,
        ICartService cart,
        IInventoryService inventory,
        IPromoCodeService promoCodes,
        IOrderNotificationService notifications,
        IAdminNotificationService adminNotifications,
        IDateTimeProvider clock,
        ILogger<OrderSettlement> logger)
    {
        _db = db;
        _cart = cart;
        _inventory = inventory;
        _promoCodes = promoCodes;
        _notifications = notifications;
        _adminNotifications = adminNotifications;
        _clock = clock;
        _logger = logger;
    }

    /// <summary>Payment states from which an order may be claimed as Paid.</summary>
    /// <remarks>
    /// Rejected = cancelled automatically because the payment did not complete; a late
    /// payment may still arrive. Cancelled (by an admin), Refunded and the paid states are
    /// deliberately excluded so a replayed return/webhook can never re-open them. A late payment
    /// for an order cancelled by an admin is only recorded, see <see cref="RecordLatePaymentAsync"/>.
    /// </remarks>
    private static readonly string[] PaymentClaimableStatuses =
    [
        PaymentStatuses.Pending,
        PaymentStatuses.Rejected,
        PaymentStatuses.Authorized
    ];

    /// <summary>Payment states from which an unpaid order may be cancelled automatically.</summary>
    private static readonly string[] PaymentCancellableStatuses =
    [
        PaymentStatuses.Pending,
        PaymentStatuses.Rejected
    ];

    public static bool IsPaid(OrderHeader order) =>
        order.PaymentStatus is PaymentStatuses.Paid or PaymentStatuses.DelayedPayment;

    public async Task MarkPaidAsync(
        OrderHeader order,
        string? userId,
        string? guestCartId,
        CancellationToken cancellationToken)
    {
        if (IsPaid(order))
            return;

        // Persist anything the verification step changed (e.g. the gateway order id) first.
        await _db.SaveChangesAsync(cancellationToken);

        var oldOrderStatus = order.OrderStatus;
        var oldPaymentStatus = order.PaymentStatus;
        var now = _clock.Now;
        bool isShort;
        var promoWithinLimits = true;

        // The return page, the webhook and the background job can all confirm the same
        // order at the same moment. The status change is therefore an atomic conditional
        // UPDATE ("claim"): only the caller whose UPDATE hits the row does the side effects,
        // and stock + promo run in the same transaction so a failure rolls the claim back
        // and a later attempt can retry cleanly.
        await using (var transaction = await _db.Database.BeginTransactionAsync(cancellationToken))
        {
            var claimed = await _db.OrderHeaders
                .Where(o => o.Id == order.Id
                    && (o.PaymentStatus == null || PaymentClaimableStatuses.Contains(o.PaymentStatus)))
                .ExecuteUpdateAsync(s => s
                    .SetProperty(o => o.PaymentStatus, PaymentStatuses.Paid)
                    .SetProperty(o => o.OrderStatus, OrderStatuses.Paid)
                    .SetProperty(o => o.PaymentDate, now),
                    cancellationToken);

            if (claimed == 0)
            {
                await transaction.RollbackAsync(cancellationToken);
                if (await RecordLatePaymentAsync(order))
                    return;

                await _db.Entry(order).ReloadAsync(cancellationToken);
                _logger.LogInformation(
                    "Order #{OrderId} payment confirmation skipped: already handled (payment status {PaymentStatus}).",
                    order.Id,
                    order.PaymentStatus);
                return;
            }

            SyncTrackedStatus(order, PaymentStatuses.Paid, OrderStatuses.Paid, now);

            // Normally held since checkout; taken now only when it was given back in between.
            isShort = await _inventory.DeductStockForOrderAsync(order.Id, cancellationToken);

            // The same goes for the promo code: normally held since checkout.
            if (order.PromoCodeId is > 0)
            {
                promoWithinLimits = await _promoCodes.RecordUsageAsync(
                    order.PromoCodeId.Value,
                    PromoUse.ForOrder(order.Id),
                    new PromoCustomer(order.ApplicationUserId, order.Email),
                    cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
        }

        // The order is paid now. Finish the rest even when the customer closes the page.
        cancellationToken = CancellationToken.None;
        await _inventory.SendStockAlertsAsync(cancellationToken);

        if (oldOrderStatus == OrderStatuses.Cancelled)
        {
            _logger.LogWarning(
                "Order #{OrderId} was paid after it had been cancelled automatically; it has been reopened as Paid.",
                order.Id);
        }

        await AuditAsync(
            order.Id,
            "Payment Confirmed",
            oldOrderStatus == OrderStatuses.Cancelled
                ? $"{order.PaymentMethod} payment confirmed by the gateway after the order had been cancelled automatically. Please review stock and fulfilment."
                : $"{order.PaymentMethod} payment confirmed by the gateway.",
            oldOrderStatus,
            order.OrderStatus,
            oldPaymentStatus,
            order.PaymentStatus,
            cancellationToken);

        if (isShort)
        {
            _logger.LogWarning("Order #{OrderId} was paid, but some of its goods are no longer in stock.", order.Id);
            await NoteAsync(
                order,
                "Stock Short",
                "Some items were already sold when this payment arrived. Check the items before shipping.",
                cancellationToken);
        }

        if (!promoWithinLimits)
        {
            _logger.LogWarning("Order #{OrderId} was paid with a promo code that had no uses left.", order.Id);
            await NoteAsync(
                order,
                "Promo Limit Passed",
                $"Promo code {order.PromoCodeText} had no uses left when this payment arrived. The discount was given anyway.",
                cancellationToken);
        }

        await _cart.ClearCartAsync(userId ?? order.ApplicationUserId, guestCartId, cancellationToken);
        await _notifications.AnnounceOrderAsync(order.Id, cancellationToken);
    }

    /// <summary>
    /// The customer paid for an order that staff had cancelled meanwhile. The order stays cancelled, and
    /// its stock, promo code and cart are left alone. The payment is recorded, so staff can refund it.
    /// </summary>
    /// <returns>False when this is another case, or when another caller has recorded the payment.</returns>
    private async Task<bool> RecordLatePaymentAsync(OrderHeader order)
    {
        // The money is taken: finish even when the customer closes the page.
        var cancellationToken = CancellationToken.None;
        var now = _clock.Now;
        var recorded = await _db.OrderHeaders
            .Where(o => o.Id == order.Id
                && o.OrderStatus == OrderStatuses.Cancelled
                && o.PaymentStatus == PaymentStatuses.Cancelled)
            .ExecuteUpdateAsync(s => s
                .SetProperty(o => o.PaymentStatus, PaymentStatuses.Paid)
                .SetProperty(o => o.PaymentDate, now),
                cancellationToken);
        if (recorded == 0)
            return false;

        SyncTrackedStatus(order, PaymentStatuses.Paid, OrderStatuses.Cancelled, now);
        _logger.LogWarning("Order #{OrderId} was paid after staff had cancelled it. It needs a refund.", order.Id);
        await AuditAsync(
            order.Id,
            "Paid After Cancel",
            $"{order.PaymentMethod} confirmed this payment after the order had been cancelled. The order stays cancelled; refund the customer.",
            OrderStatuses.Cancelled,
            OrderStatuses.Cancelled,
            PaymentStatuses.Cancelled,
            PaymentStatuses.Paid,
            cancellationToken);
        await _adminNotifications.NotifyLatePaymentAsync(order.Id, cancellationToken);
        return true;
    }

    public async Task CancelUnpaidAsync(
        OrderHeader order,
        CancellationToken cancellationToken,
        string? reason = null,
        string paymentStatus = PaymentStatuses.Rejected)
    {
        if (IsPaid(order) || order.OrderStatus == OrderStatuses.Cancelled)
            return;

        await _db.SaveChangesAsync(cancellationToken);

        var oldOrderStatus = order.OrderStatus;
        var oldPaymentStatus = order.PaymentStatus;
        var now = _clock.Now;

        // Atomic and conditional, like the paid claim: if a confirmation won the race a
        // moment ago this UPDATE matches nothing, so a paid order is never cancelled.
        var cancelled = await _db.OrderHeaders
            .Where(o => o.Id == order.Id
                && o.OrderStatus != OrderStatuses.Cancelled
                && (o.PaymentStatus == null || PaymentCancellableStatuses.Contains(o.PaymentStatus)))
            .ExecuteUpdateAsync(s => s
                .SetProperty(o => o.OrderStatus, OrderStatuses.Cancelled)
                .SetProperty(o => o.PaymentStatus, paymentStatus)
                .SetProperty(o => o.PaymentDate, now),
                cancellationToken);

        if (cancelled == 0)
        {
            await _db.Entry(order).ReloadAsync(cancellationToken);
            _logger.LogInformation(
                "Order #{OrderId} not cancelled: its status changed meanwhile (payment status {PaymentStatus}).",
                order.Id,
                order.PaymentStatus);
            return;
        }

        SyncTrackedStatus(order, paymentStatus, OrderStatuses.Cancelled, now);
        await _inventory.ReleaseReservedStockAsync(order.Id, cancellationToken);

        await _promoCodes.ReleaseUsageAsync(PromoUse.ForOrder(order.Id), cancellationToken);

        await AuditAsync(
            order.Id,
            "Payment Not Completed",
            reason ?? $"{order.PaymentMethod} payment was not completed; order cancelled automatically.",
            oldOrderStatus,
            order.OrderStatus,
            oldPaymentStatus,
            order.PaymentStatus,
            cancellationToken);
    }

    /// <summary>Records something staff should know about an order whose status does not change.</summary>
    public Task NoteAsync(OrderHeader order, string action, string details, CancellationToken cancellationToken) =>
        AuditAsync(
            order.Id, action, details,
            order.OrderStatus, order.OrderStatus, order.PaymentStatus, order.PaymentStatus,
            cancellationToken);

    /// <summary>
    /// Mirrors a status change made with ExecuteUpdate onto the tracked entity without
    /// marking it modified (the database already has these values).
    /// </summary>
    private void SyncTrackedStatus(OrderHeader order, string paymentStatus, string orderStatus, DateTime paymentDate)
    {
        var entry = _db.Entry(order);
        entry.Property(o => o.PaymentStatus).CurrentValue = paymentStatus;
        entry.Property(o => o.PaymentStatus).OriginalValue = paymentStatus;
        entry.Property(o => o.OrderStatus).CurrentValue = orderStatus;
        entry.Property(o => o.OrderStatus).OriginalValue = orderStatus;
        entry.Property(o => o.PaymentDate).CurrentValue = paymentDate;
        entry.Property(o => o.PaymentDate).OriginalValue = paymentDate;
    }

    /// <summary>
    /// Records a status change made by the system (gateway callback, webhook or background
    /// job) in the same audit trail admins see. Never throws.
    /// </summary>
    private async Task AuditAsync(
        int orderId,
        string action,
        string? details,
        string? oldOrderStatus,
        string? newOrderStatus,
        string? oldPaymentStatus,
        string? newPaymentStatus,
        CancellationToken cancellationToken)
    {
        try
        {
            var now = _clock.Now;
            _db.OrderAuditLogs.Add(new OrderAuditLog
            {
                OrderHeaderId = orderId,
                Action = action,
                ActionDetails = details is { Length: > 500 } ? details[..500] : details,
                PerformedByUserEmail = "system",
                OldOrderStatus = oldOrderStatus,
                NewOrderStatus = newOrderStatus,
                OldPaymentStatus = oldPaymentStatus,
                NewPaymentStatus = newPaymentStatus,
                ActionDate = now,
                CreatedBy = "system",
                CreatedDate = now,
                IsDeleted = false
            });
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Could not write audit entry '{Action}' for order #{OrderId}", action, orderId);
        }
    }
}
