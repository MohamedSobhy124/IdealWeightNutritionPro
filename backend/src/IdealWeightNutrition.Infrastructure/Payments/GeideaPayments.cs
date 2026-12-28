using IdealWeightNutrition.Application.Abstractions;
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

/// <summary>Card payments at Geidea: starts them, and asks Geidea what became of them.</summary>
internal sealed class GeideaPayments
{
    private readonly AppDbContext _db;
    private readonly GatewayClients _clients;
    private readonly GeideaSettings _settings;
    private readonly AppUrlOptions _urls;
    private readonly IOrderAccessTokenService _accessTokens;
    private readonly ILogger<GeideaPayments> _logger;

    public GeideaPayments(
        AppDbContext db,
        GatewayClients clients,
        IOptions<GeideaSettings> settings,
        IOptions<AppUrlOptions> urls,
        IOrderAccessTokenService accessTokens,
        ILogger<GeideaPayments> logger)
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
        CreateOrderRequest request,
        CancellationToken cancellationToken)
    {
        var started = await StartAsync(
            new GeideaPaymentRequest
            {
                Amount = order.OrderTotal,
                OrderId = PaymentTarget.For(order).Reference,
                CustomerEmail = order.Email ?? request.Email,
                CustomerPhone = order.PhoneNumber,
                // Geidea uses this one address for its callback (POST) and to send the customer back (GET).
                ReturnUrl = _accessTokens.ReturnAddress(CallbackBase, GatewayPaths.GeideaCallback, order)
            },
            cancellationToken);

        order.SessionId = started.SessionId;
        order.PaymentIntentId = started.SessionId;
        await _db.SaveChangesAsync(cancellationToken);
        return started;
    }

    public async Task<PaymentInitiationResult> StartAsync(
        ServicePurchase purchase,
        CreateServicePurchaseRequest request,
        CancellationToken cancellationToken)
    {
        var started = await StartAsync(
            new GeideaPaymentRequest
            {
                Amount = purchase.AmountPaid,
                OrderId = PaymentTarget.For(purchase).Reference,
                CustomerEmail = request.Email,
                CustomerPhone = request.PhoneNumber,
                ReturnUrl = ReturnAddresses.ForPurchase(CallbackBase, purchase)
            },
            cancellationToken);

        purchase.SessionId = started.SessionId;
        purchase.PaymentIntentId = PaymentMethods.Geidea;
        await _db.SaveChangesAsync(cancellationToken);
        return started;
    }

    public async Task<PaymentCheck> CheckAsync(OrderHeader order, CancellationToken cancellationToken)
    {
        var (check, geideaOrderId) = await FindAsync(order, cancellationToken);
        if (check.IsPaid)
            order.GatewayOrderId = geideaOrderId;
        return _logger.LogUnclear(check, PaymentTarget.For(order));
    }

    public async Task<PaymentCheck> CheckAsync(ServicePurchase purchase, CancellationToken cancellationToken)
    {
        var target = PaymentTarget.For(purchase);
        var (check, geideaOrderId) = await FindAsync(
            target, id => _db.GeideaPaymentIsTakenAsync(purchase, id, cancellationToken), cancellationToken);
        if (check.IsPaid)
            purchase.GatewayOrderId = geideaOrderId;
        return _logger.LogUnclear(check, target);
    }

    /// <summary>What Geidea knows about the payment of this order, with Geidea's own id. Changes nothing.</summary>
    public Task<(PaymentCheck Check, string? GeideaOrderId)> FindAsync(OrderHeader order, CancellationToken cancellationToken) =>
        FindAsync(
            PaymentTarget.For(order),
            id => _db.GeideaPaymentIsTakenAsync(order, id, cancellationToken),
            cancellationToken);

    private async Task<(PaymentCheck Check, string? GeideaOrderId)> FindAsync(
        PaymentTarget target,
        Func<string?, Task<bool>> isTaken,
        CancellationToken cancellationToken)
    {
        var answer = await _clients.Geidea.VerifyPaymentAsync(target.Reference, cancellationToken);
        var check = PaymentCheck.ForGeidea(answer, target.Amount);
        if (check.IsPaid && await isTaken(answer.GeideaOrderId))
            check = new(PaymentCheckResult.Unclear, "This payment may belong to another order or service purchase.");
        return (check, answer.GeideaOrderId);
    }

    private string CallbackBase => string.IsNullOrWhiteSpace(_settings.CallbackUrlOverride)
        ? _urls.PublicApiBaseUrl.TrimEnd('/')
        : _settings.CallbackUrlOverride.TrimEnd('/');

    private async Task<PaymentInitiationResult> StartAsync(GeideaPaymentRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(_settings.CallbackUrlOverride) && !IsPublicHttps(request.ReturnUrl))
        {
            throw _logger.PaymentNotStarted(PaymentMethods.Geidea,
                "Geidea requires a public HTTPS callback URL. Set Geidea:CallbackUrlOverride in appsettings (e.g. ngrok URL) for local testing.");
        }

        var response = await _clients.Geidea.CreatePaymentAsync(request, cancellationToken);
        return response.Success
            ? new PaymentInitiationResult { SessionId = response.SessionId, RedirectUrl = response.PaymentUrl }
            : throw _logger.PaymentNotStarted(PaymentMethods.Geidea, response.Message);
    }

    private static bool IsPublicHttps(string address) =>
        address.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
        && !address.Contains("localhost", StringComparison.OrdinalIgnoreCase)
        && !address.Contains("127.0.0.1", StringComparison.OrdinalIgnoreCase);
}
