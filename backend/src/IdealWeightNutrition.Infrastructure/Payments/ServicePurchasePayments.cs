using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Contracts.Services;
using IdealWeightNutrition.Domain.Constants;
using IdealWeightNutrition.Domain.Services;
using IdealWeightNutrition.Infrastructure.Persistence;
using IdealWeightNutrition.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace IdealWeightNutrition.Infrastructure.Payments;

/// <summary>
/// Payments of service purchases: starts them, and settles the purchase when the customer or a gateway
/// comes back. Until a purchase is paid, its PaymentIntentId holds the name of the gateway.
/// </summary>
internal sealed class ServicePurchasePayments
{
    private readonly AppDbContext _db;
    private readonly GeideaPayments _geidea;
    private readonly TamaraPayments _tamara;
    private readonly TabbyPayments _tabby;
    private readonly IPromoCodeService _promoCodes;
    private readonly IOrderNotificationService _notifications;
    private readonly IDateTimeProvider _clock;
    private readonly ILogger<ServicePurchasePayments> _logger;

    public ServicePurchasePayments(
        AppDbContext db,
        GeideaPayments geidea,
        TamaraPayments tamara,
        TabbyPayments tabby,
        IPromoCodeService promoCodes,
        IOrderNotificationService notifications,
        IDateTimeProvider clock,
        ILogger<ServicePurchasePayments> logger)
    {
        _db = db;
        _geidea = geidea;
        _tamara = tamara;
        _tabby = tabby;
        _promoCodes = promoCodes;
        _notifications = notifications;
        _clock = clock;
        _logger = logger;
    }

    public Task<PaymentInitiationResult> StartAsync(
        ServicePurchase purchase,
        ServiceSubscription service,
        CreateServicePurchaseRequest request,
        CancellationToken cancellationToken)
    {
        // Set before the payment starts, so it is stored together with the payment session.
        purchase.GatewayReference = GatewayReference.ForService(purchase.Id);
        return (purchase.PaymentIntentId ?? request.PaymentMethod) switch
        {
            PaymentMethods.Geidea => _geidea.StartAsync(purchase, request, cancellationToken),
            PaymentMethods.Tamara => _tamara.StartAsync(purchase, service, request, cancellationToken),
            PaymentMethods.Tabby => _tabby.StartAsync(purchase, service, request, cancellationToken),
            _ => throw new InvalidOperationException("Unsupported online payment method.")
        };
    }

    /// <summary>Asks the gateway of this purchase about its payment. Null for a purchase without one.</summary>
    public async Task<PaymentCheck?> CheckAsync(ServicePurchase purchase, CancellationToken cancellationToken) =>
        purchase.PaymentIntentId switch
        {
            PaymentMethods.Geidea => await _geidea.CheckAsync(purchase, cancellationToken),
            PaymentMethods.Tamara => await _tamara.CheckAsync(purchase, null, cancellationToken),
            PaymentMethods.Tabby => await _tabby.CheckAsync(PaymentTarget.For(purchase), purchase.SessionId, cancellationToken),
            _ => null
        };

    public async Task<CompleteServicePaymentResponse> CompleteAsync(int purchaseId, CancellationToken cancellationToken)
    {
        var purchase = await RequireAsync(purchaseId, cancellationToken);
        if (IsPaid(purchase))
            return Answer(purchase, isPaid: true, "Payment already completed.");

        var check = await CheckAsync(purchase, cancellationToken)
            ?? throw new InvalidOperationException("Service purchase does not require online payment completion.");
        if (!check.IsPaid)
            return Answer(purchase, isPaid: false, "The payment is not confirmed yet.");

        await MarkPaidAsync(purchase, cancellationToken);
        return Answer(purchase, isPaid: true, "Payment confirmed.");
    }

    public async Task<CompleteServicePaymentResponse> HandleReturnAsync(
        int purchaseId,
        string? status,
        string? tamaraOrderId,
        string? tabbyPaymentId,
        CancellationToken cancellationToken)
    {
        var gateway = await _db.ServicePurchases
            .Where(p => p.Id == purchaseId)
            .Select(p => p.PaymentIntentId)
            .FirstOrDefaultAsync(cancellationToken);

        return gateway switch
        {
            PaymentMethods.Tamara =>
                await HandleTamaraReturnAsync(purchaseId, status ?? "success", tamaraOrderId, cancellationToken),
            PaymentMethods.Tabby =>
                await HandleTabbyReturnAsync(purchaseId, status ?? string.Empty, tabbyPaymentId, cancellationToken),
            _ => await CompleteAsync(purchaseId, cancellationToken)
        };
    }

    public async Task<CompleteServicePaymentResponse> HandleTamaraReturnAsync(
        int purchaseId,
        string status,
        string? tamaraOrderId,
        CancellationToken cancellationToken)
    {
        if (!status.Equals("success", StringComparison.OrdinalIgnoreCase))
        {
            return new CompleteServicePaymentResponse
            {
                PurchaseId = purchaseId,
                PaymentStatus = PaymentStatuses.Pending,
                IsPaid = false,
                Message = "Payment was not completed."
            };
        }

        var purchase = await RequireAsync(purchaseId, cancellationToken);

        // A Tamara order id from the return URL that differs from the stored one is only
        // accepted if Tamara confirms it was created for this purchase.
        var isOther = !string.IsNullOrEmpty(tamaraOrderId) && tamaraOrderId != purchase.SessionId;
        var check = await _tamara.CheckAsync(purchase, isOther ? tamaraOrderId : null, cancellationToken, isFromCustomer: isOther);
        if (!check.IsPaid)
            return Answer(purchase, isPaid: false, check.Message);

        if (isOther)
            purchase.SessionId = tamaraOrderId;
        await MarkPaidAsync(purchase, cancellationToken);
        return Answer(purchase, isPaid: true, check.Message);
    }

    public async Task<CompleteServicePaymentResponse> HandleTabbyReturnAsync(
        int purchaseId,
        string status,
        string? paymentId,
        CancellationToken cancellationToken)
    {
        var purchase = await RequireAsync(purchaseId, cancellationToken);
        var answer = await _tabby.CheckReturnAsync(PaymentTarget.For(purchase), purchase.SessionId, paymentId, cancellationToken);

        _logger.LogInformation(
            "Tabby return for service purchase {PurchaseId}: return status {ReturnStatus}, verified paid {IsPaid}",
            purchase.Id,
            status,
            answer.IsPaid);

        if (!answer.IsPaid)
            return Answer(purchase, isPaid: false, "Tabby payment was not completed.");

        purchase.SessionId = answer.NewPaymentId ?? purchase.SessionId;
        await MarkPaidAsync(purchase, cancellationToken);
        return Answer(purchase, isPaid: true);
    }

    public async Task HandleGeideaCallbackAsync(int purchaseId, CancellationToken cancellationToken)
    {
        var purchase = await _db.ServicePurchases.FirstOrDefaultAsync(p => p.Id == purchaseId, cancellationToken);
        if (purchase is null || IsPaid(purchase))
            return;

        // Same rule as product orders: unauthenticated callback = "check now" only.
        var check = await _geidea.CheckAsync(purchase, cancellationToken);
        if (check.IsPaid)
            await MarkPaidAsync(purchase, cancellationToken);
        else if (check.Result == PaymentCheckResult.Failed)
            await CancelUnpaidAsync(purchase, cancellationToken);
    }

    public async Task MarkPaidAsync(ServicePurchase purchase, CancellationToken cancellationToken)
    {
        if (IsPaid(purchase))
            return;

        await _db.SaveChangesAsync(cancellationToken);

        // Atomic claim, so concurrent confirmations approve the purchase exactly once. One that was
        // cancelled only because the payment was late is active again; one that staff cancelled is not.
        var now = _clock.Now;
        await using (var transaction = await _db.Database.BeginTransactionAsync(cancellationToken))
        {
            var claimed = await _db.ServicePurchases
                .Where(p => p.Id == purchase.Id
                    && p.PaymentStatus != ServicePayments.Approved
                    && p.PaymentStatus != PaymentStatuses.Paid
                    && p.PaymentStatus != PaymentStatuses.Refunded)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(p => p.Status, p => p.Status == Cancelled && p.PaymentStatus == PaymentStatuses.Rejected ? Active : p.Status)
                    .SetProperty(p => p.PaymentStatus, ServicePayments.Approved)
                    .SetProperty(p => p.PurchaseDate, now),
                    cancellationToken);

            if (claimed == 0)
            {
                await transaction.RollbackAsync(cancellationToken);
                await _db.Entry(purchase).ReloadAsync(cancellationToken);
                return;
            }

            if (purchase.PromoCodeId is { } promoId
                && !await _promoCodes.RecordUsageAsync(
                    promoId,
                    PromoUse.ForService(purchase.Id),
                    new PromoCustomer(purchase.ApplicationUserId, purchase.GuestEmail),
                    cancellationToken))
            {
                _logger.LogWarning("Service purchase #{PurchaseId} was paid with a promo code that had no uses left.", purchase.Id);
            }

            await transaction.CommitAsync(cancellationToken);
        }

        // It is paid now. Finish the rest even when the customer closes the page.
        await _db.Entry(purchase).ReloadAsync(CancellationToken.None);
        await _notifications.AnnounceServicePurchaseAsync(purchase.Id, CancellationToken.None);
    }

    /// <summary>
    /// Cancels a purchase whose payment did not complete and gives its promo code back. Atomic, like the
    /// paid claim: a purchase that was paid a moment ago is never cancelled.
    /// </summary>
    public async Task CancelUnpaidAsync(ServicePurchase purchase, CancellationToken cancellationToken)
    {
        if (IsPaid(purchase) || purchase.Status == Cancelled)
            return;

        await _db.SaveChangesAsync(cancellationToken);
        var cancelled = await _db.ServicePurchases
            .Where(p => p.Id == purchase.Id
                && p.Status != Cancelled
                && (p.PaymentStatus == PaymentStatuses.Pending || p.PaymentStatus == PaymentStatuses.Rejected))
            .ExecuteUpdateAsync(s => s
                .SetProperty(p => p.PaymentStatus, PaymentStatuses.Rejected)
                .SetProperty(p => p.Status, Cancelled),
                cancellationToken);

        await _db.Entry(purchase).ReloadAsync(cancellationToken);
        if (cancelled > 0)
            await _promoCodes.ReleaseUsageAsync(PromoUse.ForService(purchase.Id), cancellationToken);
    }

    private const string Active = "Active";
    private const string Cancelled = "Cancelled";

    private static bool IsPaid(ServicePurchase purchase) => ServicePayments.IsPaid(purchase.PaymentStatus);

    private async Task<ServicePurchase> RequireAsync(int purchaseId, CancellationToken cancellationToken) =>
        await _db.ServicePurchases.FirstOrDefaultAsync(p => p.Id == purchaseId, cancellationToken)
        ?? throw new InvalidOperationException("Service purchase not found.");

    private static CompleteServicePaymentResponse Answer(ServicePurchase purchase, bool isPaid, string? message = null) => new()
    {
        PurchaseId = purchase.Id,
        PaymentStatus = purchase.PaymentStatus,
        IsPaid = isPaid,
        Message = message
    };
}
