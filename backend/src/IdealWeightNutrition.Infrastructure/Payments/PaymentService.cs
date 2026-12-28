using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Contracts.Cart;
using IdealWeightNutrition.Contracts.Checkout;
using IdealWeightNutrition.Contracts.Services;
using IdealWeightNutrition.Domain.Checkout;
using IdealWeightNutrition.Domain.Services;

namespace IdealWeightNutrition.Infrastructure.Payments;

/// <summary>The one door to everything about payments; the work is done by the classes next to it.</summary>
internal sealed class PaymentService : IPaymentService
{
    private readonly AvailablePaymentMethods _methods;
    private readonly OrderPayments _orders;
    private readonly ServicePurchasePayments _purchases;
    private readonly TamaraWebhook _tamaraWebhook;
    private readonly PendingPaymentChecks _pending;

    public PaymentService(
        AvailablePaymentMethods methods,
        OrderPayments orders,
        ServicePurchasePayments purchases,
        TamaraWebhook tamaraWebhook,
        PendingPaymentChecks pending)
    {
        _methods = methods;
        _orders = orders;
        _purchases = purchases;
        _tamaraWebhook = tamaraWebhook;
        _pending = pending;
    }

    public Task<PaymentMethodsResponse> GetAvailableMethodsAsync(
        decimal orderTotal, CancellationToken cancellationToken = default) =>
        _methods.GetAsync(orderTotal, cancellationToken);

    public Task<PaymentInitiationResult> InitiateAsync(
        OrderHeader order, IReadOnlyList<CartItemDto> cartItems, CreateOrderRequest request, CancellationToken cancellationToken = default) =>
        _orders.StartAsync(order, cartItems, request, cancellationToken);

    public Task<CompletePaymentResponse> CompleteAsync(
        int orderId, string? userId, string? guestCartId, CancellationToken cancellationToken = default) =>
        _orders.CompleteAsync(orderId, userId, guestCartId, cancellationToken);

    public Task<CompletePaymentResponse> HandleTamaraReturnAsync(
        int orderId, string status, string? tamaraOrderId, string? userId, string? guestCartId, CancellationToken cancellationToken = default) =>
        _orders.HandleTamaraReturnAsync(orderId, status, tamaraOrderId, userId, guestCartId, cancellationToken);

    public Task<CompletePaymentResponse> HandleTabbyReturnAsync(
        int orderId, string status, string? paymentId, string? userId, string? guestCartId, CancellationToken cancellationToken = default) =>
        _orders.HandleTabbyReturnAsync(orderId, status, paymentId, userId, guestCartId, cancellationToken);

    public Task HandleGeideaCallbackAsync(int orderId, CancellationToken cancellationToken = default) =>
        _orders.HandleGeideaCallbackAsync(orderId, cancellationToken);

    public Task<TamaraWebhookAckResponse> HandleTamaraWebhookAsync(
        TamaraNotificationPayload notification, string? authorizationHeader, CancellationToken cancellationToken = default) =>
        _tamaraWebhook.HandleAsync(notification, authorizationHeader, cancellationToken);

    public Task<PaymentInitiationResult> InitiateServicePurchaseAsync(
        ServicePurchase purchase, ServiceSubscription service, CreateServicePurchaseRequest request, CancellationToken cancellationToken = default) =>
        _purchases.StartAsync(purchase, service, request, cancellationToken);

    public Task<CompleteServicePaymentResponse> CompleteServicePurchaseAsync(
        int purchaseId, CancellationToken cancellationToken = default) =>
        _purchases.CompleteAsync(purchaseId, cancellationToken);

    public Task HandleServiceGeideaCallbackAsync(int purchaseId, CancellationToken cancellationToken = default) =>
        _purchases.HandleGeideaCallbackAsync(purchaseId, cancellationToken);

    public Task<CompleteServicePaymentResponse> HandleServiceTamaraReturnAsync(
        int purchaseId, string status, string? tamaraOrderId, CancellationToken cancellationToken = default) =>
        _purchases.HandleTamaraReturnAsync(purchaseId, status, tamaraOrderId, cancellationToken);

    public Task<CompleteServicePaymentResponse> HandleServiceTabbyReturnAsync(
        int purchaseId, string status, string? paymentId, CancellationToken cancellationToken = default) =>
        _purchases.HandleTabbyReturnAsync(purchaseId, status, paymentId, cancellationToken);

    public Task<CompleteServicePaymentResponse> HandleServiceReturnAsync(
        int purchaseId, string? status, string? tamaraOrderId, string? tabbyPaymentId, CancellationToken cancellationToken = default) =>
        _purchases.HandleReturnAsync(purchaseId, status, tamaraOrderId, tabbyPaymentId, cancellationToken);

    public Task VerifyPendingPaymentsAsync(CancellationToken cancellationToken = default) => _pending.RunAsync(cancellationToken);
}
