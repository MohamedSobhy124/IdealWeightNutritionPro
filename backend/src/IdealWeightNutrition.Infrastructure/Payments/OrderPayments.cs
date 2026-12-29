using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Contracts.Cart;
using IdealWeightNutrition.Contracts.Checkout;
using IdealWeightNutrition.Domain.Checkout;
using IdealWeightNutrition.Domain.Constants;
using IdealWeightNutrition.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace IdealWeightNutrition.Infrastructure.Payments;

/// <summary>Payments of product orders: starts them, and settles the order when the customer or a gateway comes back.</summary>
internal sealed class OrderPayments
{
    private readonly AppDbContext _db;
    private readonly GeideaPayments _geidea;
    private readonly TamaraPayments _tamara;
    private readonly TabbyPayments _tabby;
    private readonly OrderSettlement _settlement;
    private readonly ILogger<OrderPayments> _logger;

    public OrderPayments(
        AppDbContext db,
        GeideaPayments geidea,
        TamaraPayments tamara,
        TabbyPayments tabby,
        OrderSettlement settlement,
        ILogger<OrderPayments> logger)
    {
        _db = db;
        _geidea = geidea;
        _tamara = tamara;
        _tabby = tabby;
        _settlement = settlement;
        _logger = logger;
    }

    public Task<PaymentInitiationResult> StartAsync(
        OrderHeader order,
        IReadOnlyList<CartItemDto> cartItems,
        CreateOrderRequest request,
        CancellationToken cancellationToken) => order.PaymentMethod switch
        {
            PaymentMethods.Geidea => _geidea.StartAsync(order, request, cancellationToken),
            PaymentMethods.Tamara => _tamara.StartAsync(order, cartItems, request, cancellationToken),
            PaymentMethods.Tabby => _tabby.StartAsync(order, cartItems, request, cancellationToken),
            _ => throw new InvalidOperationException("Unsupported online payment method.")
        };

    /// <summary>Asks the gateway of this order about its payment. Null for an order without one.</summary>
    public async Task<PaymentCheck?> CheckAsync(OrderHeader order, CancellationToken cancellationToken) => order.PaymentMethod switch
    {
        PaymentMethods.Geidea => await _geidea.CheckAsync(order, cancellationToken),
        PaymentMethods.Tamara => await _tamara.CheckAsync(order, null, cancellationToken),
        PaymentMethods.Tabby => await _tabby.CheckAsync(PaymentTarget.For(order), order.SessionId, cancellationToken),
        _ => null
    };

    public async Task<CompletePaymentResponse> CompleteAsync(
        int orderId,
        string? userId,
        string? guestCartId,
        CancellationToken cancellationToken)
    {
        var order = await RequireAsync(orderId, cancellationToken);
        if (OrderSettlement.IsPaid(order))
            return Answer(order, isPaid: true, "Payment already completed.");

        var check = await CheckAsync(order, cancellationToken)
            ?? throw new InvalidOperationException("Order does not require online payment completion.");
        if (!check.IsPaid)
            return Answer(order, isPaid: false, "The payment is not confirmed yet.");

        await _settlement.MarkPaidAsync(order, userId, guestCartId, cancellationToken);
        return Answer(order, isPaid: true, "Payment confirmed.");
    }

    public async Task<CompletePaymentResponse> HandleTamaraReturnAsync(
        int orderId,
        string status,
        string? tamaraOrderId,
        string? userId,
        string? guestCartId,
        CancellationToken cancellationToken)
    {
        if (!status.Equals("success", StringComparison.OrdinalIgnoreCase))
            return await HandleTamaraFailureAsync(orderId, tamaraOrderId, cancellationToken);

        var order = await RequireAsync(orderId, cancellationToken);

        // The Tamara order id in the return URL can be edited by the customer. The id we
        // stored when the checkout was created wins; a URL id is only used when we have none,
        // and then only if Tamara confirms it was created for this order.
        var isOther = !string.IsNullOrEmpty(tamaraOrderId) && tamaraOrderId != order.PaymentIntentId;
        var fromCustomer = isOther && string.IsNullOrEmpty(order.PaymentIntentId);
        if (isOther && !fromCustomer)
        {
            _logger.LogWarning(
                "Tamara return for order #{OrderId} carried Tamara order {QueryId}, but {StoredId} is stored; using the stored id.",
                order.Id,
                tamaraOrderId,
                order.PaymentIntentId);
        }

        var check = await _tamara.CheckAsync(order, fromCustomer ? tamaraOrderId : null, cancellationToken, fromCustomer);
        if (!check.IsPaid)
            return Answer(order, isPaid: false, check.Message);

        await _settlement.MarkPaidAsync(order, userId, guestCartId, cancellationToken);
        return Answer(order, isPaid: true);
    }

    private async Task<CompletePaymentResponse> HandleTamaraFailureAsync(
        int orderId,
        string? tamaraOrderId,
        CancellationToken cancellationToken)
    {
        // The URL is public, so never trust its status on its own: only close the
        // order now when Tamara itself reports it declined, cancelled or expired.
        var order = await _db.OrderHeaders.FirstOrDefaultAsync(o => o.Id == orderId, cancellationToken);
        var tamaraId = order?.PaymentIntentId ?? tamaraOrderId;
        if (order is { PaymentMethod: PaymentMethods.Tamara }
            && !OrderSettlement.IsPaid(order)
            && !string.IsNullOrEmpty(tamaraId))
        {
            try
            {
                if (await _tamara.FindFailureAsync(tamaraId, cancellationToken) is { } reported)
                    await _settlement.CancelUnpaidAsync(order, cancellationToken, $"Tamara reports the payment as \"{reported}\".");
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                _logger.LogWarning(ex, "Could not verify failed Tamara return for order #{OrderId}", orderId);
            }
        }

        return new CompletePaymentResponse
        {
            OrderId = orderId,
            OrderStatus = order?.OrderStatus ?? OrderStatuses.Pending,
            PaymentStatus = order?.PaymentStatus ?? PaymentStatuses.Pending,
            IsPaid = false,
            Message = "Payment was not completed."
        };
    }

    public async Task<CompletePaymentResponse> HandleTabbyReturnAsync(
        int orderId,
        string status,
        string? paymentId,
        string? userId,
        string? guestCartId,
        CancellationToken cancellationToken)
    {
        var order = await RequireAsync(orderId, cancellationToken);
        var answer = await _tabby.CheckReturnAsync(PaymentTarget.For(order), order.SessionId, paymentId, cancellationToken);
        if (answer.NewPaymentId is { } newPaymentId)
        {
            order.SessionId = newPaymentId;
            order.PaymentIntentId = newPaymentId;
            await _db.SaveChangesAsync(cancellationToken);
        }

        _logger.LogInformation(
            "Tabby return for order {OrderId}: return status {ReturnStatus}, Tabby status {TabbyStatus}, verified paid {IsPaid}",
            order.Id,
            status,
            answer.Status,
            answer.IsPaid);

        if (!answer.IsPaid)
        {
            if (answer.HasFailed)
                await _settlement.CancelUnpaidAsync(order, cancellationToken, $"Tabby reports the payment as \"{answer.Status}\".");
            return Answer(order, isPaid: false, "Tabby payment was not completed.");
        }

        await _settlement.MarkPaidAsync(order, userId, guestCartId, cancellationToken);
        return Answer(order, isPaid: true);
    }

    public async Task HandleGeideaCallbackAsync(int orderId, CancellationToken cancellationToken)
    {
        var order = await _db.OrderHeaders.FirstOrDefaultAsync(o => o.Id == orderId, cancellationToken);
        if (order is null || OrderSettlement.IsPaid(order))
            return;

        // The callback itself is unauthenticated (only an order id in the query), so it is
        // treated purely as a "go check now" signal: Geidea is asked server to server, and the
        // order is cancelled only when Geidea reports a definite failure. Anything else is left
        // pending for the background reconciliation, so a forged callback can neither mark an
        // order paid nor cancel one while the customer is still paying.
        var check = await _geidea.CheckAsync(order, cancellationToken);
        if (check.IsPaid)
        {
            await _settlement.MarkPaidAsync(order, order.ApplicationUserId, null, cancellationToken);
        }
        else if (check.Result == PaymentCheckResult.Failed)
        {
            await _settlement.CancelUnpaidAsync(
                order,
                cancellationToken,
                $"Geidea callback: payment was not completed. {check.Message}");
        }
        else
        {
            _logger.LogInformation(
                "Geidea callback for order {OrderId}: not paid yet ({Message}); left pending for reconciliation.",
                order.Id,
                check.Message);
        }
    }

    private async Task<OrderHeader> RequireAsync(int orderId, CancellationToken cancellationToken) =>
        await _db.OrderHeaders.FirstOrDefaultAsync(o => o.Id == orderId, cancellationToken)
        ?? throw new InvalidOperationException("Order not found.");

    private static CompletePaymentResponse Answer(OrderHeader order, bool isPaid, string? message = null) => new()
    {
        OrderId = order.Id,
        OrderStatus = order.OrderStatus ?? (isPaid ? OrderStatuses.Paid : OrderStatuses.Pending),
        PaymentStatus = order.PaymentStatus ?? (isPaid ? PaymentStatuses.Paid : PaymentStatuses.Pending),
        IsPaid = isPaid,
        Message = isPaid && order.OrderStatus == OrderStatuses.Cancelled
            ? "This order was cancelled before the payment arrived. The payment will be refunded."
            : message
    };
}
