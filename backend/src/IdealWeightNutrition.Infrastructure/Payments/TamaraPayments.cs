using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Contracts.Cart;
using IdealWeightNutrition.Contracts.Checkout;
using IdealWeightNutrition.Contracts.Services;
using IdealWeightNutrition.Domain.Checkout;
using IdealWeightNutrition.Domain.Constants;
using IdealWeightNutrition.Domain.Services;
using IdealWeightNutrition.Infrastructure.Options;
using IdealWeightNutrition.Infrastructure.Persistence;
using IdealWeightNutrition.Infrastructure.Services;
using IdealWeightNutrition.Utility;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IdealWeightNutrition.Infrastructure.Payments;

/// <summary>Payments at Tamara: starts them, and asks Tamara what became of them.</summary>
internal sealed class TamaraPayments
{
    private readonly AppDbContext _db;
    private readonly GatewayClients _clients;
    private readonly TamaraSettings _settings;
    private readonly AppUrlOptions _urls;
    private readonly IOrderAccessTokenService _accessTokens;
    private readonly ILogger<TamaraPayments> _logger;

    public TamaraPayments(
        AppDbContext db,
        GatewayClients clients,
        IOptions<TamaraSettings> settings,
        IOptions<AppUrlOptions> urls,
        IOrderAccessTokenService accessTokens,
        ILogger<TamaraPayments> logger)
    {
        _db = db;
        _clients = clients;
        _settings = settings.Value;
        _urls = urls.Value;
        _accessTokens = accessTokens;
        _logger = logger;
    }

    public async Task<PaymentInitiationResult> StartAsync(
        OrderHeader order,
        IReadOnlyList<CartItemDto> cartItems,
        CreateOrderRequest request,
        CancellationToken cancellationToken)
    {
        var response = await StartAsync(
            new TamaraPaymentRequest
            {
                OrderReferenceId = PaymentTarget.For(order).Reference,
                TotalAmount = order.OrderTotal,
                Discount = Discount("Promo discount", order.DiscountAmount),
                Description = $"Order {order.Id}",
                Customer = Customer(
                    order.Name,
                    order.PhoneNumber,
                    order.Email ?? request.Email,
                    order.StreetAddress,
                    order.City,
                    order.State,
                    string.IsNullOrWhiteSpace(order.PostalCode) ? "00000" : order.PostalCode),
                Items = cartItems
                    .Select(item => new TamaraItem(
                        item.ProductId, "Physical", OrderLineNames.WithVariant(item.Title, item.VariantName), item.Quantity, item.UnitPrice))
                    .ToList(),
                SuccessUrl = _accessTokens.ReturnAddress(ApiBase, GatewayPaths.TamaraReturn, order, "success"),
                FailureUrl = _accessTokens.ReturnAddress(ApiBase, GatewayPaths.TamaraReturn, order, "failure"),
                CancelUrl = $"{ShopBase}/checkout",
                NotificationUrl = ApiBase + GatewayPaths.TamaraWebhook
            },
            cancellationToken);

        order.SessionId = response.CheckoutId;
        order.PaymentIntentId = response.OrderId;
        await _db.SaveChangesAsync(cancellationToken);
        return new PaymentInitiationResult { RedirectUrl = response.CheckoutUrl };
    }

    public async Task<PaymentInitiationResult> StartAsync(
        ServicePurchase purchase,
        ServiceSubscription service,
        CreateServicePurchaseRequest request,
        CancellationToken cancellationToken)
    {
        var response = await StartAsync(
            new TamaraPaymentRequest
            {
                OrderReferenceId = PaymentTarget.For(purchase).Reference,
                TotalAmount = purchase.AmountPaid,
                Discount = Discount("Discount", purchase.DiscountAmount),
                Description = service.Title.Length > 200 ? service.Title[..200] : service.Title,
                Customer = Customer(request.Name, request.PhoneNumber, request.Email, "UAE", "Dubai", "Dubai", "00000"),
                Items = [new TamaraItem(service.Id, "Digital", service.Title, 1, purchase.AmountPaid)],
                SuccessUrl = ReturnAddresses.ForPurchase(ApiBase, purchase, "success"),
                FailureUrl = ReturnAddresses.ForPurchase(ApiBase, purchase, "failure"),
                CancelUrl = $"{ShopBase}/services/{service.Id}/checkout",
                NotificationUrl = ApiBase + GatewayPaths.TamaraWebhook
            },
            cancellationToken);

        purchase.SessionId = response.OrderId ?? response.CheckoutId;
        purchase.PaymentIntentId = PaymentMethods.Tamara;
        await _db.SaveChangesAsync(cancellationToken);
        return new PaymentInitiationResult { RedirectUrl = response.CheckoutUrl };
    }

    /// <param name="tamaraOrderId">Another Tamara order than the stored one.</param>
    /// <param name="isFromCustomer">
    /// True when <paramref name="tamaraOrderId"/> came from the return address rather than from us: the
    /// Tamara order must then report this order as its reference, and nothing is authorised before that.
    /// </param>
    public async Task<PaymentCheck> CheckAsync(
        OrderHeader order,
        string? tamaraOrderId,
        CancellationToken cancellationToken,
        bool isFromCustomer = false)
    {
        var (check, approvedId) = await CheckAsync(
            PaymentTarget.For(order),
            tamaraOrderId ?? order.PaymentIntentId ?? order.SessionId,
            isFromCustomer,
            cancellationToken);
        if (!string.IsNullOrEmpty(approvedId))
            order.PaymentIntentId = approvedId;
        return check;
    }

    /// <inheritdoc cref="CheckAsync(OrderHeader, string?, CancellationToken, bool)"/>
    public async Task<PaymentCheck> CheckAsync(
        ServicePurchase purchase,
        string? tamaraOrderId,
        CancellationToken cancellationToken,
        bool isFromCustomer = false) =>
        (await CheckAsync(PaymentTarget.For(purchase), tamaraOrderId ?? purchase.SessionId, isFromCustomer, cancellationToken)).Check;

    /// <returns>What Tamara calls it when the payment was declined, cancelled or expired; otherwise null.</returns>
    public async Task<string?> FindFailureAsync(string tamaraOrderId, CancellationToken cancellationToken)
    {
        var details = await _clients.Tamara.GetOrderDetailsAsync(tamaraOrderId, cancellationToken);
        return PaymentVerificationRules.TamaraApiIndicatesCancelled(details.Success, details.Status) ? details.Status : null;
    }

    private async Task<(PaymentCheck Check, string? ApprovedId)> CheckAsync(
        PaymentTarget target,
        string? tamaraOrderId,
        bool isFromCustomer,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(tamaraOrderId))
            return (new(PaymentCheckResult.NotFound, "Tamara payment reference not found."), null);

        var details = await _clients.Tamara.GetOrderDetailsAsync(tamaraOrderId, cancellationToken);

        if (isFromCustomer
            && !(target.HasOwnReference
                && PaymentVerificationRules.TamaraOrderBelongsTo(details.Success, details.OrderReferenceId, target.Reference)))
        {
            _logger.LogWarning(
                "Tamara order {TamaraOrderId} from the return URL was not accepted for {EntityType} {EntityId}: reference {Reference}.",
                tamaraOrderId, target.Kind, target.Id, details.OrderReferenceId);
            return (new(PaymentCheckResult.Unclear, $"Tamara order could not be matched to this {target.Kind}."), null);
        }

        if (details.Success
            && (PaymentVerificationRules.TamaraIndicatesApproved(details.Status)
                || PaymentVerificationRules.TamaraIndicatesConfirmed(details.Status)))
        {
            if (details.TotalAmount is { } paid && !PaymentVerificationRules.AmountsMatch(target.Amount, paid))
            {
                _logger.LogWarning(
                    "Tamara amount mismatch for {EntityType} {EntityId}: expected {Expected}, got {Actual}",
                    target.Kind, target.Id, target.Amount, paid);
                return (new(PaymentCheckResult.Unclear, "Tamara payment amount does not match the order total."), details.OrderId);
            }

            return (PaymentVerificationRules.TamaraIndicatesConfirmed(details.Status)
                ? new(PaymentCheckResult.Paid, "Tamara payment approved.")
                : await ConfirmAsync(target, tamaraOrderId), details.OrderId);
        }

        var authorised = await _clients.Tamara.AuthorizeOrderAsync(tamaraOrderId);
        return (authorised.Success
            ? new(PaymentCheckResult.Paid, "Tamara payment authorized.")
            : PaymentCheck.ForUnapprovedTamara(
                details, details.Message ?? authorised.Message ?? "Tamara payment verification failed."), null);
    }

    /// <summary>
    /// The customer has finished at Tamara. That is not a payment yet: Tamara drops it after 72 hours
    /// unless it is authorised. Never cut short, because Tamara may already be working on it.
    /// </summary>
    private async Task<PaymentCheck> ConfirmAsync(PaymentTarget target, string tamaraOrderId)
    {
        var authorised = await _clients.Tamara.AuthorizeOrderAsync(tamaraOrderId);
        if (authorised.Success)
            return new(PaymentCheckResult.Paid, "Tamara payment authorized.");

        // The webhook and the returning customer can ask at the same moment, and an answer can get lost.
        var now = await _clients.Tamara.GetOrderDetailsAsync(tamaraOrderId);
        if (now.Success && PaymentVerificationRules.TamaraIndicatesConfirmed(now.Status))
            return new(PaymentCheckResult.Paid, "Tamara payment authorized.");

        _logger.LogWarning(
            "Tamara did not confirm the payment of {EntityType} {EntityId}: {Message}", target.Kind, target.Id, authorised.Message);
        return new(PaymentCheckResult.Unclear, $"The customer finished at Tamara, but Tamara did not confirm the payment: {authorised.Message}");
    }

    private async Task<TamaraPaymentResponse> StartAsync(TamaraPaymentRequest request, CancellationToken cancellationToken)
    {
        if (!_settings.Enabled)
            throw new InvalidOperationException("Tamara payment is not available.");

        var response = await _clients.Tamara.CreateCheckoutAsync(request, cancellationToken);
        return response.Success && !string.IsNullOrEmpty(response.CheckoutUrl)
            ? response
            : throw _logger.PaymentNotStarted(PaymentMethods.Tamara, response.Message);
    }

    private string ApiBase => _urls.PublicApiBaseUrl.TrimEnd('/');
    private string ShopBase => _urls.FrontendBaseUrl.TrimEnd('/');

    private static (string Name, decimal Amount)? Discount(string name, decimal? amount) =>
        amount is > 0 ? (name, amount.Value) : null;

    private static TamaraCustomer Customer(
        string name, string phone, string email, string street, string city, string region, string postalCode)
    {
        var parts = name.Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
        return new(parts[0], parts.Length > 1 ? parts[1] : parts[0], LocalNumber(phone), email, street, city, region, postalCode);
    }

    private static string LocalNumber(string phone)
    {
        var digits = new string(phone.Where(char.IsDigit).ToArray());
        if (digits.StartsWith("971", StringComparison.Ordinal))
            digits = digits[3..];
        return digits.StartsWith('0') ? digits[1..] : digits;
    }
}
