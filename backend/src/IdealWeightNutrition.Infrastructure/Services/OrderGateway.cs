using IdealWeightNutrition.Domain.Checkout;
using IdealWeightNutrition.Domain.Constants;
using IdealWeightNutrition.Infrastructure.Options;
using IdealWeightNutrition.Infrastructure.Payments;
using IdealWeightNutrition.Infrastructure.Persistence;
using IdealWeightNutrition.Utility;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IdealWeightNutrition.Infrastructure.Services;

internal enum GatewayRefundOutcome
{
    Sent,
    Refused,
    /// <summary>No clear answer: the money may have been sent.</summary>
    Unknown
}

internal sealed record GatewayRefund(GatewayRefundOutcome Outcome, string? RefundId = null, string? Message = null);

/// <summary>Moves money for an existing order: capture, cancel and refund at Geidea, Tabby or Tamara.</summary>
internal interface IOrderGateway
{
    /// <summary>Tamara only releases the money once the shipment is captured. Throws on failure.</summary>
    /// <param name="shippedAt">In UTC.</param>
    Task<string?> CaptureOnShippingAsync(OrderHeader order, string carrier, DateTime shippedAt, CancellationToken cancellationToken);

    /// <summary>
    /// Cancels/voids the payment at the gateway. Ok=false with Blocking=true means the
    /// payment is already captured and must be refunded instead.
    /// </summary>
    Task<(bool Ok, bool Blocking, string Message)> CancelAsync(OrderHeader order, CancellationToken cancellationToken);

    /// <summary>False when the order has no payment at a gateway, so a refund can only be recorded.</summary>
    bool CanRefund(OrderHeader order);

    /// <param name="refund">Already saved, because its number goes to the gateway.</param>
    /// <param name="wholeOrder">The full amount, with nothing refunded before.</param>
    Task<GatewayRefund> RefundAsync(OrderHeader order, OrderRefund refund, bool wholeOrder);
}

internal sealed class OrderGateway : IOrderGateway
{
    private readonly AppDbContext _db;
    private readonly GatewayClients _clients;
    private readonly GeideaPayments _geideaPayments;
    private readonly GeideaSettings _geidea;
    private readonly TamaraSettings _tamara;
    private readonly TappySettings _tabby;
    private readonly AppUrlOptions _urls;
    private readonly ILogger<OrderGateway> _logger;

    public OrderGateway(
        AppDbContext db,
        GatewayClients clients,
        GeideaPayments geideaPayments,
        IOptions<GeideaSettings> geidea,
        IOptions<TamaraSettings> tamara,
        IOptions<TappySettings> tabby,
        IOptions<AppUrlOptions> urls,
        ILogger<OrderGateway> logger)
    {
        _db = db;
        _clients = clients;
        _geideaPayments = geideaPayments;
        _geidea = geidea.Value;
        _tamara = tamara.Value;
        _tabby = tabby.Value;
        _urls = urls.Value;
        _logger = logger;
    }

    // ---- shipping

    public async Task<string?> CaptureOnShippingAsync(
        OrderHeader order,
        string carrier,
        DateTime shippedAt,
        CancellationToken cancellationToken)
    {
        if (order.PaymentMethod != PaymentMethods.Tamara
            || string.IsNullOrEmpty(order.PaymentIntentId)
            || !_tamara.Enabled
            || !OrderRules.IsPaymentSettled(order.PaymentStatus))
        {
            return null;
        }

        var status = (await _clients.Tamara.GetOrderDetailsAsync(order.PaymentIntentId, cancellationToken)).Status;
        if (TamaraIsCaptured(status))
            return "Tamara payment was already captured.";
        if (Mentions(status, "cancel", "declin", "expire"))
        {
            throw new InvalidOperationException(
                $"Tamara reports this order as \"{status}\", so it cannot be shipped. Check the order in the Tamara dashboard.");
        }

        var capture = await _clients.Tamara.CaptureOrderAsync(order.PaymentIntentId, new TamaraCapture(
            order.OrderTotal,
            order.DiscountAmount is > 0 ? order.DiscountAmount : null,
            await TamaraItemsAsync(order, cancellationToken),
            carrier,
            shippedAt));
        if (!capture.Success)
        {
            _logger.LogWarning("Tamara capture failed for order #{OrderId}: {Message}", order.Id, capture.Message);
            throw new InvalidOperationException(
                $"Tamara payment capture failed, so the order was not shipped: {capture.Message}");
        }

        return string.IsNullOrEmpty(capture.Id) ? "Tamara payment captured." : $"Tamara payment captured ({capture.Id}).";
    }

    // ---- cancelling

    public async Task<(bool Ok, bool Blocking, string Message)> CancelAsync(
        OrderHeader order,
        CancellationToken cancellationToken)
    {
        try
        {
            return order.PaymentMethod switch
            {
                PaymentMethods.Tamara => await CancelAtTamaraAsync(order, cancellationToken),
                PaymentMethods.Geidea => await CancelAtGeideaAsync(order, cancellationToken),
                PaymentMethods.Tabby => await CancelAtTabbyAsync(order, cancellationToken),
                _ => (true, false, string.Empty)
            };
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogError(ex, "Gateway cancel threw for order #{OrderId} ({Method})", order.Id, order.PaymentMethod);
            return (false, false, $"{order.PaymentMethod} cancellation error: {ex.Message}");
        }
    }

    private async Task<(bool Ok, bool Blocking, string Message)> CancelAtTamaraAsync(OrderHeader order, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(order.PaymentIntentId) || !_tamara.Enabled)
            return (false, false, "Tamara is not configured or the order has no Tamara reference.");

        var status = (await _clients.Tamara.GetOrderDetailsAsync(order.PaymentIntentId, cancellationToken)).Status;
        if (TamaraIsCaptured(status))
        {
            return (false, true,
                "Tamara has already captured this payment (the order shipped). Use a refund instead of cancelling.");
        }
        if (Mentions(status, "cancel"))
            return (true, false, "Cancelled with Tamara.");
        if (Mentions(status, "declin", "expire"))
            return (true, false, "This payment is no longer open at Tamara.");
        if (Mentions(status, "approved"))
        {
            return (false, false,
                $"Tamara cancellation failed: Order cannot be cancelled. Current status: {status}. "
                + "Tamara cancels a payment only after it was authorised. Check the order in the Tamara dashboard.");
        }

        return Cancelled(PaymentMethods.Tamara, await _clients.Tamara.CancelOrderAsync(
            order.PaymentIntentId, order.OrderTotal, await TamaraItemsAsync(order, cancellationToken)));
    }

    private async Task<(bool Ok, bool Blocking, string Message)> CancelAtGeideaAsync(OrderHeader order, CancellationToken cancellationToken)
    {
        var (payment, geideaOrderId) = await _geideaPayments.FindAsync(order, cancellationToken);
        if (payment.IsPaid)
        {
            return (false, true, OrderRules.IsPaymentSettled(order.PaymentStatus)
                ? "Geidea has already taken this payment. Refund the order instead of cancelling it."
                : "Geidea reports this order as paid. Recheck the payment, then refund it if needed.");
        }
        if (payment.Result == PaymentCheckResult.NotFound)
            return (true, false, "No card payment was started at Geidea.");
        if (payment.Result == PaymentCheckResult.Unclear || geideaOrderId is null)
            return (false, false, $"Check this payment in the Geidea portal: {payment.Message}");

        return Cancelled(PaymentMethods.Geidea, await _clients.Geidea.CancelPaymentAsync(geideaOrderId));
    }

    private async Task<(bool Ok, bool Blocking, string Message)> CancelAtTabbyAsync(OrderHeader order, CancellationToken cancellationToken)
    {
        if (TabbyPayment(order) is not { } paymentId || !_tabby.Enabled)
            return (false, false, "Tabby is not configured or the order has no Tabby reference.");

        var payment = await _clients.Tabby.VerifyPaymentAsync(paymentId, cancellationToken);
        if (payment.IsCaptured)
            return (false, true, "Tabby has already taken this payment. Refund the order instead of cancelling it.");
        if (PaymentVerificationRules.TabbyIndicatesFailure(payment))
            return (true, false, "This payment is no longer open at Tabby.");

        return Cancelled(PaymentMethods.Tabby, await _clients.Tabby.CancelPaymentAsync(paymentId));
    }

    private static (bool Ok, bool Blocking, string Message) Cancelled(string gateway, GatewayResult result) =>
        result.Success ? (true, false, $"Cancelled with {gateway}.") : (false, false, $"{gateway} cancellation failed: {result.Message}");

    // ---- refunds

    public bool CanRefund(OrderHeader order) => order.PaymentMethod switch
    {
        PaymentMethods.Geidea => true,
        PaymentMethods.Tamara => !string.IsNullOrEmpty(order.PaymentIntentId) && _tamara.Enabled,
        PaymentMethods.Tabby => TabbyPayment(order) is not null,
        _ => false
    };

    public async Task<GatewayRefund> RefundAsync(OrderHeader order, OrderRefund refund, bool wholeOrder)
    {
        try
        {
            return order.PaymentMethod switch
            {
                PaymentMethods.Tamara => await RefundAtTamaraAsync(order, refund, wholeOrder),
                PaymentMethods.Geidea => await RefundAtGeideaAsync(order, refund),
                PaymentMethods.Tabby => await RefundAtTabbyAsync(order, refund, wholeOrder),
                _ => Refused($"Refunds for payment method '{order.PaymentMethod}' cannot be sent.")
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Gateway refund threw for order #{OrderId} ({Method})", order.Id, order.PaymentMethod);
            return new(GatewayRefundOutcome.Unknown, Message: ex.Message);
        }
    }

    private async Task<GatewayRefund> RefundAtTamaraAsync(OrderHeader order, OrderRefund refund, bool wholeOrder)
    {
        var payment = await _clients.Tamara.GetOrderDetailsAsync(order.PaymentIntentId!);
        if (payment.Success && !TamaraIsCaptured(payment.Status))
            return await RefundUncapturedAsync(order, wholeOrder);

        return Answer(order, await _clients.Tamara.RefundOrderAsync(
            order.PaymentIntentId!, refund.Amount, refund.Reason ?? $"Refund for order {order.Id}"));
    }

    private async Task<GatewayRefund> RefundAtTabbyAsync(OrderHeader order, OrderRefund refund, bool wholeOrder)
    {
        var paymentId = TabbyPayment(order)!;
        var payment = await _clients.Tabby.VerifyPaymentAsync(paymentId);
        if (payment is { Success: true, IsCaptured: false })
            return await RefundUncapturedAsync(order, wholeOrder);

        return Answer(order, await _clients.Tabby.RefundPaymentAsync(
            paymentId, refund.Amount, $"refund-{refund.Id}", refund.Reason));
    }

    /// <summary>
    /// Tamara and Tabby can only refund a payment they have captured. Until then it is merely authorised:
    /// giving everything back is a cancellation, and giving back a part is not possible.
    /// </summary>
    private async Task<GatewayRefund> RefundUncapturedAsync(OrderHeader order, bool wholeOrder)
    {
        if (!wholeOrder)
        {
            return Refused(order.PaymentMethod == PaymentMethods.Tamara
                ? "Tamara has not captured this payment yet (the order has not shipped). Partial refunds are only possible after shipping; cancel the order instead."
                : "Tabby has not captured this payment yet, so it cannot give back a part of it. Capture it in the Tabby dashboard first, or cancel the order.");
        }

        var cancel = await CancelAsync(order, CancellationToken.None);
        return cancel.Ok ? new(GatewayRefundOutcome.Sent) : Refused(cancel.Message);
    }

    private async Task<GatewayRefund> RefundAtGeideaAsync(OrderHeader order, OrderRefund refund)
    {
        // Orders paid before the id was saved: ask Geidea for it. Nothing was sent if that fails.
        if (order.GatewayOrderId is null)
        {
            var (payment, geideaOrderId) = await _geideaPayments.FindAsync(order, CancellationToken.None);
            if (!payment.IsPaid || geideaOrderId is null)
                return Refused($"Geidea did not confirm the payment of this order, so no refund was sent: {payment.Message}");

            order.GatewayOrderId = geideaOrderId;
            await _db.OrderHeaders.Where(o => o.Id == order.Id).ExecuteUpdateAsync(
                s => s.SetProperty(o => o.GatewayOrderId, geideaOrderId));
        }

        return Answer(order, await _clients.Geidea.RefundPaymentAsync(
            order.GatewayOrderId, refund.Amount, GeideaCallbackUrl(order.Id)));
    }

    /// <summary>Geidea reports the refund here too. It is only a "check again" signal and changes nothing.</summary>
    private string? GeideaCallbackUrl(int orderId)
    {
        var root = string.IsNullOrWhiteSpace(_geidea.CallbackUrlOverride) ? _urls.PublicApiBaseUrl : _geidea.CallbackUrlOverride;
        return root?.StartsWith("https://", StringComparison.OrdinalIgnoreCase) == true
            ? $"{root.TrimEnd('/')}{GatewayPaths.GeideaCallback}?orderId={orderId}"
            : null;
    }

    private static GatewayRefund Refused(string message) => new(GatewayRefundOutcome.Refused, Message: message);

    private static GatewayRefund Answer(OrderHeader order, GatewayResult result) =>
        result.Success ? new(GatewayRefundOutcome.Sent, result.Id)
        : result.OutcomeUnknown ? new(GatewayRefundOutcome.Unknown, Message: result.Message)
        : Refused($"{order.PaymentMethod} refused the refund: {result.Message}");

    // ---- helpers

    /// <summary>The payment the customer came back with, which can differ from the one that was started.</summary>
    private static string? TabbyPayment(OrderHeader order) =>
        !string.IsNullOrEmpty(order.SessionId) ? order.SessionId
        : !string.IsNullOrEmpty(order.PaymentIntentId) ? order.PaymentIntentId
        : null;

    private static bool TamaraIsCaptured(string? status) => Mentions(status, "captur", "refund");

    private static bool Mentions(string? status, params string[] words) =>
        status is not null && words.Any(word => status.Contains(word, StringComparison.OrdinalIgnoreCase));

    private async Task<IReadOnlyList<TamaraItem>> TamaraItemsAsync(OrderHeader order, CancellationToken cancellationToken) =>
        (await _db.OrderDetails
            .AsNoTracking()
            .Where(d => d.OrderHeaderId == order.Id)
            .Select(d => new { d.ProductId, d.Count, d.Price, Title = _db.Products.Where(p => p.Id == d.ProductId).Select(p => p.Title).FirstOrDefault() })
            .ToListAsync(cancellationToken))
        .Select(d => new TamaraItem(d.ProductId, "Physical", d.Title ?? $"Product {d.ProductId}", d.Count, d.Price))
        .ToList();
}
