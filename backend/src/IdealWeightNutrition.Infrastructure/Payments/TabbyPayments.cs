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

/// <param name="NewPaymentId">
/// Set when the customer came back with another payment than the stored one, and Tabby confirms that it
/// pays for this order or purchase.
/// </param>
/// <param name="Status">Tabby's own word for the state of the payment.</param>
/// <param name="HasFailed">Tabby says that the payment made for this order or purchase failed.</param>
internal sealed record TabbyReturn(bool IsPaid, string? NewPaymentId, string? Status, bool HasFailed);

/// <summary>Payments at Tabby: starts them, and asks Tabby what became of them.</summary>
internal sealed class TabbyPayments
{
    private readonly AppDbContext _db;
    private readonly GatewayClients _clients;
    private readonly TappySettings _settings;
    private readonly AppUrlOptions _urls;
    private readonly IOrderAccessTokenService _accessTokens;
    private readonly ILogger<TabbyPayments> _logger;

    public TabbyPayments(
        AppDbContext db,
        GatewayClients clients,
        IOptions<TappySettings> settings,
        IOptions<AppUrlOptions> urls,
        IOrderAccessTokenService accessTokens,
        ILogger<TabbyPayments> logger)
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
        if (!_settings.Enabled)
            throw new InvalidOperationException("Tabby payment is not available.");

        var response = await StartAsync(
            new TappyPaymentRequest
            {
                Amount = order.OrderTotal,
                Discount = order.DiscountAmount ?? 0,
                OrderId = PaymentTarget.For(order).Reference,
                Description = $"Order #{order.Id}",
                CustomerName = order.Name,
                CustomerEmail = order.Email ?? request.Email,
                CustomerPhone = order.PhoneNumber,
                ShippingCity = order.City,
                ShippingAddress = order.StreetAddress,
                ShippingPostalCode = order.PostalCode,
                Items = cartItems
                    .Select(item => new TabbyOrderItem(
                        item.ProductId,
                        OrderLineNames.WithVariant(item.Title, item.VariantName),
                        OrderLineNames.WithVariant(item.Title, item.VariantName),
                        item.Quantity,
                        item.UnitPrice,
                        Picture(item.ImageUrl),
                        $"{ShopBase}/product/{item.Slug}",
                        "General"))
                    .ToList(),
                ReturnUrl = _accessTokens.ReturnAddress(ApiBase, GatewayPaths.TabbyReturn, order),
                CancelUrl = $"{ShopBase}/checkout"
            },
            cancellationToken);

        order.SessionId = response.PaymentId;
        await _db.SaveChangesAsync(cancellationToken);
        return new PaymentInitiationResult { RedirectUrl = response.PaymentUrl };
    }

    public async Task<PaymentInitiationResult> StartAsync(
        ServicePurchase purchase,
        ServiceSubscription service,
        CreateServicePurchaseRequest request,
        CancellationToken cancellationToken)
    {
        var title = service.Title.Length > 200 ? service.Title[..200] : service.Title;
        var checkout = $"{ShopBase}/services/{service.Id}";

        var response = await StartAsync(
            new TappyPaymentRequest
            {
                Amount = purchase.AmountPaid,
                Discount = purchase.DiscountAmount,
                OrderId = PaymentTarget.For(purchase).Reference,
                Description = title,
                CustomerName = request.Name,
                CustomerEmail = request.Email,
                CustomerPhone = request.PhoneNumber,
                ShippingCity = "Dubai",
                ShippingAddress = "UAE",
                ShippingPostalCode = "00000",
                Items =
                [
                    new TabbyOrderItem(
                        service.Id,
                        title,
                        service.Description ?? title,
                        1,
                        purchase.AmountPaid,
                        Picture(service.ImageUrl),
                        checkout,
                        "Services")
                ],
                ReturnUrl = ReturnAddresses.ForPurchase(ApiBase, purchase),
                CancelUrl = $"{checkout}/checkout"
            },
            cancellationToken);

        purchase.SessionId = response.PaymentId;
        purchase.PaymentIntentId = PaymentMethods.Tabby;
        await _db.SaveChangesAsync(cancellationToken);
        return new PaymentInitiationResult { RedirectUrl = response.PaymentUrl };
    }

    /// <summary>Asks about the payment that was stored when it was started.</summary>
    public async Task<PaymentCheck> CheckAsync(PaymentTarget target, string? storedPaymentId, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(storedPaymentId))
            return new(PaymentCheckResult.NotFound, "Tabby payment reference not found.");

        return Judge(await _clients.Tabby.VerifyPaymentAsync(storedPaymentId, cancellationToken), target);
    }

    /// <summary>
    /// Asks about the payment a customer came back with. The status in the return address is only a hint
    /// and never trusted, because anyone can edit it: Tabby itself has to confirm that the payment was
    /// made for this order or purchase, with the right amount.
    /// </summary>
    public async Task<TabbyReturn> CheckReturnAsync(
        PaymentTarget target,
        string? storedPaymentId,
        string? returnedPaymentId,
        CancellationToken cancellationToken)
    {
        var paymentId = !string.IsNullOrEmpty(returnedPaymentId) ? returnedPaymentId : storedPaymentId;
        if (string.IsNullOrEmpty(paymentId))
            return new(false, null, null, false);

        var isOther = !string.Equals(paymentId, storedPaymentId, StringComparison.Ordinal);
        var answer = await _clients.Tabby.VerifyPaymentAsync(paymentId, cancellationToken);
        var isForTarget = (!isOther || target.HasOwnReference)
            && PaymentVerificationRules.TabbyPaymentBelongsTo(answer, target.Reference, requireReference: isOther);
        var isPaid = isForTarget && Judge(answer, target).IsPaid;

        return new(
            isPaid,
            isPaid && isOther ? paymentId : null,
            answer.Status,
            !isPaid && isForTarget && PaymentVerificationRules.TabbyIndicatesFailure(answer));
    }

    private PaymentCheck Judge(TappyPaymentStatusResponse answer, PaymentTarget target)
    {
        var verdict = PaymentCheck.ForTabby(answer, target.Amount, target.Reference);
        if (!verdict.IsPaid && answer is { Success: true, IsPaid: true })
        {
            _logger.LogWarning(
                "Tabby payment {PaymentId} rejected for {EntityType} {EntityId}: {Reason} (reference {Reference}, amount {Amount}, expected {Expected})",
                answer.PaymentId,
                target.Kind,
                target.Id,
                verdict.Message,
                answer.OrderReferenceId,
                answer.Amount,
                target.Amount);
        }

        return verdict;
    }

    private async Task<TappyPaymentResponse> StartAsync(TappyPaymentRequest request, CancellationToken cancellationToken)
    {
        var response = await _clients.Tabby.CreatePaymentAsync(request, cancellationToken);
        if (response.Success && !string.IsNullOrEmpty(response.PaymentUrl))
            return response;

        if (!response.IsRejected)
            throw _logger.PaymentNotStarted(PaymentMethods.Tabby, response.Message);

        _logger.LogInformation("Tabby does not offer this payment: {Reason}", response.RejectionReason);
        throw new InvalidOperationException(response.Message);
    }

    private string ApiBase => _urls.PublicApiBaseUrl.TrimEnd('/');
    private string ShopBase => _urls.FrontendBaseUrl.TrimEnd('/');

    private string Picture(string? address) =>
        string.IsNullOrWhiteSpace(address) ? $"{ShopBase}/favicon.ico"
        : address.StartsWith("http", StringComparison.OrdinalIgnoreCase) ? address
        : $"{ShopBase}/{address.TrimStart('/')}";
}
