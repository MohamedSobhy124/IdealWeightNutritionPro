using IdealWeightNutrition.Contracts.Checkout;
using IdealWeightNutrition.Domain.Checkout;
using IdealWeightNutrition.Domain.Constants;
using IdealWeightNutrition.Domain.Services;
using IdealWeightNutrition.Infrastructure.Persistence;
using IdealWeightNutrition.Utility;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IdealWeightNutrition.Infrastructure.Payments;

/// <summary>Messages from Tamara about an order. They say where to look; what counts is what Tamara's API answers.</summary>
internal sealed class TamaraWebhook
{
    private readonly AppDbContext _db;
    private readonly GatewayClients _clients;
    private readonly TamaraPayments _tamara;
    private readonly OrderSettlement _settlement;
    private readonly ServicePurchasePayments _purchases;
    private readonly TamaraSettings _settings;
    private readonly ILogger<TamaraWebhook> _logger;

    public TamaraWebhook(
        AppDbContext db,
        GatewayClients clients,
        TamaraPayments tamara,
        OrderSettlement settlement,
        ServicePurchasePayments purchases,
        IOptions<TamaraSettings> settings,
        ILogger<TamaraWebhook> logger)
    {
        _db = db;
        _clients = clients;
        _tamara = tamara;
        _settlement = settlement;
        _purchases = purchases;
        _settings = settings.Value;
        _logger = logger;
    }

    public async Task<TamaraWebhookAckResponse> HandleAsync(
        TamaraNotificationPayload notification,
        string? authorizationHeader,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(notification.OrderId))
        {
            _logger.LogWarning("Tamara webhook received without order_id.");
            return new TamaraWebhookAckResponse { Success = false, Message = "Invalid payload — order_id is required." };
        }

        var tamaraOrderId = notification.OrderId;
        if (!IsFromTamara(authorizationHeader))
        {
            _logger.LogWarning("Tamara webhook rejected due to missing or invalid Authorization header.");
            return Answer(false, "Invalid authorization header.");
        }

        _logger.LogInformation(
            "Tamara webhook: OrderId={OrderId}, ReferenceId={ReferenceId}, OrderStatus={OrderStatus}, PaymentStatus={PaymentStatus}",
            tamaraOrderId,
            notification.OrderReferenceId,
            notification.OrderStatus,
            notification.PaymentStatus);

        var (order, purchase) = await FindAsync(tamaraOrderId, notification.OrderReferenceId, cancellationToken);
        if (order is null && purchase is null)
        {
            _logger.LogWarning("Tamara webhook: no local order or service purchase for Tamara order {OrderId}.", tamaraOrderId);
            return Answer(false, "Order not found.");
        }

        var details = await _clients.Tamara.GetOrderDetailsAsync(tamaraOrderId, cancellationToken);
        if (details.Success)
            _logger.LogInformation("Tamara API status for {OrderId}: status={Status}", tamaraOrderId, details.Status);

        if (PaymentVerificationRules.TamaraIndicatesApproved(notification.OrderStatus)
            || PaymentVerificationRules.TamaraIndicatesApproved(notification.PaymentStatus)
            || PaymentVerificationRules.TamaraIndicatesApproved(details.Status))
        {
            var check = order is not null
                ? await ConfirmAsync(order, tamaraOrderId, cancellationToken)
                : await ConfirmAsync(purchase!, tamaraOrderId, cancellationToken);
            return check.IsPaid
                ? Answer(true, order is not null ? "Order authorized and marked paid." : "Service purchase authorized and marked paid.")
                : Answer(false, check.Message ?? "Tamara payment verification failed.");
        }

        // Cancel only when Tamara's API confirms it; the webhook body alone is not trusted.
        if (!PaymentVerificationRules.TamaraApiIndicatesCancelled(details.Success, details.Status))
            return Answer(true, "Notification acknowledged.");

        if (order is not null)
        {
            await _settlement.CancelUnpaidAsync(
                order,
                cancellationToken,
                $"Tamara reports the order as \"{details.Status}\" (webhook, confirmed with the Tamara API).");
            return Answer(true, "Order cancelled.");
        }

        await _purchases.CancelUnpaidAsync(purchase!, cancellationToken);
        _logger.LogInformation("Tamara webhook: service purchase {PurchaseId} is {Status}.", purchase!.Id, purchase.Status);
        return Answer(true, "Service purchase cancelled.");

        TamaraWebhookAckResponse Answer(bool success, string message) =>
            new() { Success = success, Message = message, TamaraOrderId = tamaraOrderId };
    }

    private async Task<(OrderHeader? Order, ServicePurchase? Purchase)> FindAsync(
        string tamaraOrderId,
        string? ourReference,
        CancellationToken cancellationToken)
    {
        if (await _db.OrderHeaders.FirstOrDefaultAsync(o => o.PaymentIntentId == tamaraOrderId, cancellationToken) is { } order)
            return (order, null);
        if (await _db.ServicePurchases.FirstOrDefaultAsync(p => p.SessionId == tamaraOrderId, cancellationToken) is { } purchase)
            return (null, purchase);
        if (!int.TryParse(ourReference, out var reference))
            return (null, null);

        var purchaseId = GatewayReference.ServicePurchaseId(reference);
        if (purchaseId is null
            && await _db.OrderHeaders.FirstOrDefaultAsync(o => o.Id == reference, cancellationToken) is { } named)
        {
            return (named, null);
        }

        // Without the separate range it can only be a purchase from before it was introduced.
        return (null, await _db.ServicePurchases.FirstOrDefaultAsync(
            p => p.PaymentIntentId == PaymentMethods.Tamara
                && (purchaseId != null ? p.Id == purchaseId : p.Id == reference && p.GatewayReference == null),
            cancellationToken));
    }

    private async Task<PaymentCheck> ConfirmAsync(OrderHeader order, string tamaraOrderId, CancellationToken cancellationToken)
    {
        if (order.PaymentIntentId != tamaraOrderId)
        {
            order.PaymentIntentId = tamaraOrderId;
            await _db.SaveChangesAsync(cancellationToken);
        }

        var check = await _tamara.CheckAsync(order, tamaraOrderId, cancellationToken);
        if (check.IsPaid)
        {
            await _settlement.MarkPaidAsync(order, order.ApplicationUserId, null, cancellationToken);
            _logger.LogInformation("Tamara webhook marked product order {OrderId} as paid.", order.Id);
        }
        else
        {
            _logger.LogWarning(
                "Tamara webhook authorization/verification failed for product order {OrderId}: {Message}", order.Id, check.Message);
        }

        return check;
    }

    private async Task<PaymentCheck> ConfirmAsync(ServicePurchase purchase, string tamaraOrderId, CancellationToken cancellationToken)
    {
        if (purchase.SessionId != tamaraOrderId)
        {
            purchase.SessionId = tamaraOrderId;
            await _db.SaveChangesAsync(cancellationToken);
        }

        var check = await _tamara.CheckAsync(purchase, tamaraOrderId, cancellationToken);
        if (check.IsPaid)
        {
            await _purchases.MarkPaidAsync(purchase, cancellationToken);
            _logger.LogInformation("Tamara webhook marked service purchase {PurchaseId} as paid.", purchase.Id);
        }
        else
        {
            _logger.LogWarning(
                "Tamara webhook authorization/verification failed for service purchase {PurchaseId}: {Message}", purchase.Id, check.Message);
        }

        return check;
    }

    private bool IsFromTamara(string? authorizationHeader)
    {
        if (string.IsNullOrWhiteSpace(_settings.NotificationToken))
        {
            _logger.LogError("Tamara webhook rejected: Tamara:NotificationToken is not configured.");
            return false;
        }

        return PaymentVerificationRules.IsValidTamaraWebhookToken(
            PaymentVerificationRules.ExtractTamaraToken(authorizationHeader, queryToken: null),
            _settings.NotificationToken);
    }
}
