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
    Task<string?> CaptureOnShippingAsync(OrderHeader order, string carrier, DateTime shippedAt, CancellationToken cancellationToken);

    /// <summary>
    /// Cancels/voids the payment at the gateway. Ok=false with Blocking=true means the
    /// payment is already captured and must be refunded instead.
    /// </summary>
    Task<(bool Ok, bool Blocking, string Message)> CancelAsync(OrderHeader order, CancellationToken cancellationToken);

    /// <summary>False when the order has no payment at a gateway, so a refund can only be recorded.</summary>
    bool CanRefund(OrderHeader order);

    /// <param name="wholeOrder">The full amount, with nothing refunded before.</param>
    Task<GatewayRefund> RefundAsync(OrderHeader order, decimal amount, bool wholeOrder, string? reason);
}

internal sealed class OrderGateway : IOrderGateway
{
    private readonly AppDbContext _db;
    private readonly GeideaSettings _geidea;
    private readonly TamaraSettings _tamara;
    private readonly TappySettings _tabby;
    private readonly AppUrlOptions _urls;
    private readonly ILogger<OrderGateway> _logger;

    public OrderGateway(
        AppDbContext db,
        IOptions<GeideaSettings> geidea,
        IOptions<TamaraSettings> tamara,
        IOptions<TappySettings> tabby,
        IOptions<AppUrlOptions> urls,
        ILogger<OrderGateway> logger)
    {
        _db = db;
        _geidea = geidea.Value;
        _tamara = tamara.Value;
        _tabby = tabby.Value;
        _urls = urls.Value;
        _logger = logger;
    }

    /// <summary>Tamara only releases the money once the shipment is captured. Throws on failure.</summary>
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

        var helper = new TamaraHelper(_tamara);
        var currency = _tamara.Currency ?? "AED";

        var state = await helper.GetOrderDetailsAsync(order.PaymentIntentId);
        var status = state.Success ? state.Status ?? string.Empty : string.Empty;

        if (TamaraIsCaptured(status))
            return "Tamara payment was already captured.";

        if (status.Contains("cancel", StringComparison.OrdinalIgnoreCase)
            || status.Contains("declin", StringComparison.OrdinalIgnoreCase)
            || status.Contains("expire", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"Tamara reports this order as \"{status}\", so it cannot be shipped. Check the order in the Tamara dashboard.");
        }

        var request = new TamaraCaptureRequest
        {
            TotalAmount = new TamaraAmount { Amount = (decimal)order.OrderTotal, Currency = currency },
            ShippingInfo = new TamaraShippingInfo
            {
                ShippedAt = shippedAt.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ"),
                ShippingCompany = carrier
            },
            TaxAmount = new TamaraAmount { Amount = 0, Currency = currency },
            ShippingAmount = new TamaraAmount { Amount = 0, Currency = currency },
            Items = await BuildTamaraItemsAsync(order, cancellationToken)
        };

        if (order.DiscountAmount is > 0)
        {
            request.Discount = new TamaraDiscount
            {
                Name = "Promo discount",
                Amount = new TamaraAmount { Amount = (decimal)order.DiscountAmount.Value, Currency = currency }
            };
        }

        var response = await helper.CaptureOrderAsync(order.PaymentIntentId, request);
        if (!response.Success)
        {
            _logger.LogWarning("Tamara capture failed for order #{OrderId}: {Message}", order.Id, response.Message);
            throw new InvalidOperationException(
                $"Tamara payment capture failed, so the order was not shipped: {response.Message}");
        }

        return string.IsNullOrEmpty(response.CaptureId)
            ? "Tamara payment captured."
            : $"Tamara payment captured ({response.CaptureId}).";
    }

    public async Task<(bool Ok, bool Blocking, string Message)> CancelAsync(
        OrderHeader order,
        CancellationToken cancellationToken)
    {
        try
        {
            switch (order.PaymentMethod)
            {
                case PaymentMethods.Tamara:
                {
                    if (string.IsNullOrEmpty(order.PaymentIntentId) || !_tamara.Enabled)
                        return (false, false, "Tamara is not configured or the order has no Tamara reference.");

                    var helper = new TamaraHelper(_tamara);
                    var state = await helper.GetOrderDetailsAsync(order.PaymentIntentId);
                    if (state.Success && TamaraIsCaptured(state.Status))
                    {
                        return (false, true,
                            "Tamara has already captured this payment (the order shipped). Use a refund instead of cancelling.");
                    }

                    var currency = _tamara.Currency ?? "AED";
                    var response = await helper.CancelOrderAsync(order.PaymentIntentId, new TamaraCancelRequest
                    {
                        TotalAmount = new TamaraAmount { Amount = (decimal)order.OrderTotal, Currency = currency },
                        Items = await BuildTamaraItemsAsync(order, cancellationToken)
                    });

                    return response.Success
                        ? (true, false, "Cancelled with Tamara.")
                        : (false, false, $"Tamara cancellation failed: {response.Message}");
                }
                case PaymentMethods.Geidea:
                {
                    var (payment, geideaOrderId) = await FindGeideaPaymentAsync(order, cancellationToken);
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

                    var response = await new GeideaHelper(_geidea).CancelPaymentAsync(geideaOrderId);
                    return response.Success
                        ? (true, false, "Cancelled with Geidea.")
                        : (false, false, $"Geidea cancellation failed: {response.Message}");
                }
                case PaymentMethods.Tabby:
                {
                    var reference = order.PaymentIntentId ?? order.SessionId;
                    if (string.IsNullOrEmpty(reference) || !_tabby.Enabled)
                        return (false, false, "Tabby is not configured or the order has no Tabby reference.");

                    var helper = new TappyHelper(_tabby);
                    var response = await helper.CancelPaymentAsync(reference);
                    return response.Success
                        ? (true, false, "Cancelled with Tabby.")
                        : (false, false, $"Tabby cancellation failed: {response.Message}");
                }
                default:
                    return (true, false, string.Empty);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Gateway cancel threw for order #{OrderId} ({Method})", order.Id, order.PaymentMethod);
            return (false, false, $"{order.PaymentMethod} cancellation error: {ex.Message}");
        }
    }

    public bool CanRefund(OrderHeader order) => order.PaymentMethod switch
    {
        PaymentMethods.Geidea => true,
        PaymentMethods.Tamara => !string.IsNullOrEmpty(order.PaymentIntentId) && _tamara.Enabled,
        PaymentMethods.Tabby => !string.IsNullOrEmpty(order.SessionId),
        _ => false
    };

    public async Task<GatewayRefund> RefundAsync(OrderHeader order, decimal amount, bool wholeOrder, string? reason)
    {
        try
        {
            switch (order.PaymentMethod)
            {
                case PaymentMethods.Tamara:
                    return await RefundTamaraAsync(order, amount, wholeOrder, reason);
                case PaymentMethods.Geidea:
                {
                    // Orders paid before the id was saved: ask Geidea for it. Nothing was sent if that fails.
                    if (order.GatewayOrderId is null)
                    {
                        var (payment, geideaOrderId) = await FindGeideaPaymentAsync(order, CancellationToken.None);
                        if (!payment.IsPaid || geideaOrderId is null)
                        {
                            return new(GatewayRefundOutcome.Refused, Message:
                                $"Geidea did not confirm the payment of this order, so no refund was sent: {payment.Message}");
                        }

                        order.GatewayOrderId = geideaOrderId;
                        await _db.OrderHeaders.Where(o => o.Id == order.Id).ExecuteUpdateAsync(
                            s => s.SetProperty(o => o.GatewayOrderId, geideaOrderId));
                    }

                    var refund = await new GeideaHelper(_geidea).RefundPaymentAsync(
                        order.GatewayOrderId, amount, GeideaCallbackUrl(order.Id));
                    return Result(refund.Success, refund.OutcomeUnknown, refund.RefundId, refund.Message);
                }
                case PaymentMethods.Tabby:
                {
                    var refund = await new TappyHelper(_tabby).RefundPaymentAsync(order.SessionId, amount, reason: reason);
                    return Result(refund.Success, refund.OutcomeUnknown, refund.RefundId, refund.Message);
                }
                default:
                    return new(GatewayRefundOutcome.Refused, Message: $"Refunds for payment method '{order.PaymentMethod}' cannot be sent.");
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Gateway refund threw for order #{OrderId} ({Method})", order.Id, order.PaymentMethod);
            return new(GatewayRefundOutcome.Unknown, Message: ex.Message);
        }
    }

    private async Task<(PaymentCheck Payment, string? GeideaOrderId)> FindGeideaPaymentAsync(
        OrderHeader order,
        CancellationToken cancellationToken)
    {
        var answer = await new GeideaHelper(_geidea).VerifyPaymentAsync(order.Id.ToString());
        var check = PaymentCheck.ForGeidea(answer, (decimal)order.OrderTotal);
        if (check.IsPaid && await _db.GeideaPaymentIsTakenAsync(order, answer.GeideaOrderId, cancellationToken))
            check = new(PaymentCheckResult.Unclear, "This payment may belong to another order or service purchase.");
        return (check, answer.GeideaOrderId);
    }

    /// <summary>Geidea reports the refund here too. It is only a "check again" signal and changes nothing.</summary>
    private string? GeideaCallbackUrl(int orderId)
    {
        var root = string.IsNullOrWhiteSpace(_geidea.CallbackUrlOverride) ? _urls.PublicApiBaseUrl : _geidea.CallbackUrlOverride;
        return root?.StartsWith("https://", StringComparison.OrdinalIgnoreCase) == true
            ? $"{root.TrimEnd('/')}{GatewayPaths.GeideaCallback}?orderId={orderId}"
            : null;
    }

    /// <summary>
    /// Tamara can only refund a captured payment. If the order never shipped the money is merely
    /// authorised: a full "refund" becomes a cancel, a partial one is impossible until capture.
    /// </summary>
    private async Task<GatewayRefund> RefundTamaraAsync(OrderHeader order, decimal amount, bool wholeOrder, string? reason)
    {
        var helper = new TamaraHelper(_tamara);
        var state = await helper.GetOrderDetailsAsync(order.PaymentIntentId);
        if (state.Success && !TamaraIsCaptured(state.Status))
        {
            if (!wholeOrder)
            {
                return new(GatewayRefundOutcome.Refused, Message:
                    "Tamara has not captured this payment yet (the order has not shipped). Partial refunds are only possible after shipping; cancel the order instead.");
            }

            var cancel = await CancelAsync(order, CancellationToken.None);
            return Result(cancel.Ok, false, null, cancel.Message);
        }

        var refund = await helper.RefundOrderAsync(order.PaymentIntentId, new TamaraRefundRequest
        {
            TotalAmount = new TamaraAmount { Amount = amount, Currency = _tamara.Currency ?? "AED" },
            Comment = reason ?? $"Refund for order {order.Id}"
        });
        return Result(refund.Success, refund.OutcomeUnknown, refund.RefundId, refund.Message);
    }

    private static GatewayRefund Result(bool success, bool unknown, string? refundId, string? message) => new(
        success ? GatewayRefundOutcome.Sent : unknown ? GatewayRefundOutcome.Unknown : GatewayRefundOutcome.Refused,
        refundId,
        success ? null : message);

    private static bool TamaraIsCaptured(string? status) =>
        !string.IsNullOrEmpty(status)
        && (status.Contains("captur", StringComparison.OrdinalIgnoreCase)
            || status.Contains("refund", StringComparison.OrdinalIgnoreCase));

    private async Task<List<TamaraItem>> BuildTamaraItemsAsync(
        OrderHeader order,
        CancellationToken cancellationToken)
    {
        var currency = _tamara.Currency ?? "AED";
        var details = await _db.OrderDetails
            .AsNoTracking()
            .Where(d => d.OrderHeaderId == order.Id)
            .ToListAsync(cancellationToken);
        var productIds = details.Select(d => d.ProductId).Distinct().ToList();
        var titles = await _db.Products
            .AsNoTracking()
            .Where(p => productIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id, p => p.Title, cancellationToken);

        TamaraAmount Money(double value) => new() { Amount = (decimal)value, Currency = currency };

        return details.Select(d =>
        {
            var title = titles.GetValueOrDefault(d.ProductId) ?? $"Product {d.ProductId}";
            return new TamaraItem
            {
                ReferenceId = d.ProductId.ToString(),
                Type = "Physical",
                Name = title.Length > 200 ? title[..200] : title,
                Sku = d.ProductId.ToString(),
                Quantity = d.Count,
                UnitPrice = Money(d.Price),
                TotalAmount = Money(d.Price * d.Count),
                DiscountAmount = Money(0),
                TaxAmount = Money(0)
            };
        }).ToList();
    }
}
