using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Domain.Checkout;
using IdealWeightNutrition.Domain.Constants;
using IdealWeightNutrition.Domain.Services;
using IdealWeightNutrition.Infrastructure.Options;
using IdealWeightNutrition.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IdealWeightNutrition.Infrastructure.Payments;

/// <summary>
/// The background check of everything that still waits for its payment: asks the gateway, then settles
/// it, cancels it after the time limit, or tells staff when the gateway gives no clear answer.
/// </summary>
internal sealed class PendingPaymentChecks
{
    private readonly AppDbContext _db;
    private readonly OrderPayments _orders;
    private readonly OrderSettlement _settlement;
    private readonly ServicePurchasePayments _purchases;
    private readonly IInventoryService _inventory;
    private readonly IAdminNotificationService _adminNotifications;
    private readonly IDateTimeProvider _clock;
    private readonly PaymentVerificationOptions _options;
    private readonly ILogger<PendingPaymentChecks> _logger;

    public PendingPaymentChecks(
        AppDbContext db,
        OrderPayments orders,
        OrderSettlement settlement,
        ServicePurchasePayments purchases,
        IInventoryService inventory,
        IAdminNotificationService adminNotifications,
        IDateTimeProvider clock,
        IOptions<PaymentVerificationOptions> options,
        ILogger<PendingPaymentChecks> logger)
    {
        _db = db;
        _orders = orders;
        _settlement = settlement;
        _purchases = purchases;
        _inventory = inventory;
        _adminNotifications = adminNotifications;
        _clock = clock;
        _options = options.Value;
        _logger = logger;
    }

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        if (!_options.Enabled)
            return;

        var now = _clock.Now;
        var threshold = now.AddMinutes(-_options.PendingOrderThresholdMinutes);

        var pendingOrders = await _db.OrderHeaders
            .Where(o =>
                o.PaymentStatus == PaymentStatuses.Pending
                && o.OrderDate < threshold
                && o.PaymentMethod != null
                && o.PaymentMethod != PaymentMethods.Cod)
            .ToListAsync(cancellationToken);

        var unconfirmed = new List<UnconfirmedPayment>();
        foreach (var order in pendingOrders)
        {
            if (await CheckAsync(order, now, cancellationToken) is { } message)
                unconfirmed.Add(new(order.Id, IsService: false, order.PaymentMethod!, message));
        }

        await ReleaseForgottenStockAsync(cancellationToken);

        var pendingPurchases = await _db.ServicePurchases
            .Where(p =>
                p.PaymentStatus == PaymentStatuses.Pending
                && p.PurchaseDate < threshold
                && p.PaymentIntentId != null
                && p.PaymentIntentId != string.Empty)
            .ToListAsync(cancellationToken);

        foreach (var purchase in pendingPurchases)
        {
            if (await CheckAsync(purchase, now, cancellationToken) is { } message)
                unconfirmed.Add(new(purchase.Id, IsService: true, purchase.PaymentIntentId!, message));
        }

        // One message for all of them: during an outage there can be many.
        if (unconfirmed.Count > 0)
            await _adminNotifications.NotifyUnconfirmedPaymentsAsync(unconfirmed, cancellationToken);
    }

    /// <returns>Why the payment is unclear, when staff should be told about it now.</returns>
    private async Task<string?> CheckAsync(OrderHeader order, DateTime now, CancellationToken cancellationToken)
    {
        try
        {
            var check = await _orders.CheckAsync(order, cancellationToken)
                ?? new PaymentCheck(PaymentCheckResult.NotPaid, "Unsupported payment method");
            switch (Decide(check, "order", order.Id, order.PaymentMethod, order.OrderDate, order.PaymentCheckAlertAt, now))
            {
                case Step.Confirm:
                    await _settlement.MarkPaidAsync(order, order.ApplicationUserId, null, cancellationToken);
                    break;
                case Step.Cancel:
                    await _settlement.CancelUnpaidAsync(order, cancellationToken);
                    break;
                case Step.TellStaff:
                    order.PaymentCheckAlertAt = now;
                    await _db.SaveChangesAsync(cancellationToken);
                    await _settlement.NoteAsync(
                        order,
                        "Payment Not Confirmed",
                        $"{order.PaymentMethod} neither confirms nor refuses this payment: {check.Message}",
                        cancellationToken);
                    return check.Message ?? "No answer.";
            }
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogError(ex, "Payment verification failed for order #{OrderId}", order.Id);
        }

        return null;
    }

    /// <inheritdoc cref="CheckAsync(OrderHeader, DateTime, CancellationToken)"/>
    private async Task<string?> CheckAsync(ServicePurchase purchase, DateTime now, CancellationToken cancellationToken)
    {
        try
        {
            if (await _purchases.CheckAsync(purchase, cancellationToken) is not { } check)
                return null;

            switch (Decide(check, "service purchase", purchase.Id, purchase.PaymentIntentId, purchase.PurchaseDate, purchase.PaymentCheckAlertAt, now))
            {
                case Step.Confirm:
                    await _purchases.MarkPaidAsync(purchase, cancellationToken);
                    break;
                case Step.Cancel:
                    await _purchases.CancelUnpaidAsync(purchase, cancellationToken);
                    break;
                case Step.TellStaff:
                    purchase.PaymentCheckAlertAt = now;
                    await _db.SaveChangesAsync(cancellationToken);
                    return check.Message ?? "No answer.";
            }
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogError(ex, "Payment verification failed for service purchase #{PurchaseId}", purchase.Id);
        }

        return null;
    }

    private enum Step { Wait, Confirm, Cancel, TellStaff }

    private Step Decide(
        PaymentCheck check,
        string kind,
        int id,
        string? method,
        DateTime createdAt,
        DateTime? lastAlert,
        DateTime now)
    {
        if (check.IsPaid)
        {
            _logger.LogInformation(
                "Payment verification: {Kind} #{Id} paid via {Method}. {Message}", kind, id, method, check.Message);
            return Step.Confirm;
        }

        if (check.Result == PaymentCheckResult.NotFound)
        {
            _logger.LogWarning(
                "Payment verification: {Kind} #{Id} not found in {Method}. Cancelling. {Message}", kind, id, method, check.Message);
            return Step.Cancel;
        }

        var ageMinutes = (now - createdAt).TotalMinutes;

        // The customer may have paid: keep the order and its stock, and keep asking. Staff are told once
        // it is past its time limit and two more checks did not help, so a short outage stays quiet; and
        // again every day while it lasts.
        if (check.Result == PaymentCheckResult.Unclear)
        {
            return ageMinutes >= _options.CancelAfterMinutes + 2 * _options.CheckIntervalMinutes
                && (lastAlert is null || now - lastAlert.Value >= TimeSpan.FromDays(1))
                    ? Step.TellStaff
                    : Step.Wait;
        }

        if (ageMinutes < _options.CancelAfterMinutes)
            return Step.Wait;

        _logger.LogWarning(
            "Payment verification: {Kind} #{Id} still unpaid after {Minutes} minutes. Cancelling.", kind, id, ageMinutes);
        return Step.Cancel;
    }

    /// <summary>Frees stock that a cancelled order still holds because the app stopped halfway.</summary>
    private async Task ReleaseForgottenStockAsync(CancellationToken cancellationToken)
    {
        var orderIds = await _db.OrderHeaders.AsNoTracking()
            .Where(o => o.StockTaken == true
                && o.OrderStatus == OrderStatuses.Cancelled
                && o.PaymentStatus == PaymentStatuses.Rejected)
            .Select(o => o.Id)
            .ToListAsync(cancellationToken);

        foreach (var orderId in orderIds)
            await _inventory.ReleaseReservedStockAsync(orderId, cancellationToken);
    }
}
