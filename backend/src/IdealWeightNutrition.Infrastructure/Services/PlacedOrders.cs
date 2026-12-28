using System.Text.Json;
using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Contracts.Checkout;
using IdealWeightNutrition.Domain.Checkout;
using IdealWeightNutrition.Domain.Constants;
using IdealWeightNutrition.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;

namespace IdealWeightNutrition.Infrastructure.Services;

/// <summary>
/// Finds the order that an earlier send of the same checkout already placed. The checkout page makes a
/// new key for each order and sends the same one again only when it got no answer, so a repeated key
/// never means "buy this twice". The unique index on the key settles requests that arrive together.
/// </summary>
internal sealed class PlacedOrders(
    AppDbContext db,
    IDistributedCache cache,
    IOrderAccessTokenService accessTokens,
    IPaymentKeyService paymentKeys,
    IDateTimeProvider clock)
{
    /// <summary>How long the same payment page is handed out again. After that a new order is placed.</summary>
    private static readonly TimeSpan PaymentKept = TimeSpan.FromMinutes(15);

    /// <summary>Longer than a gateway needs to answer, so an order without a payment page by then never gets one.</summary>
    private static readonly TimeSpan StillStarting = TimeSpan.FromMinutes(2);

    private sealed record Payment(string? SessionId, string? RedirectUrl, bool AccountCreated, bool AccountLinked);

    /// <summary>The answer for the order placed with this key; null when a new order may be placed.</summary>
    public async Task<CreateOrderResponse?> FindAsync(
        string key,
        CreateOrderRequest request,
        string paymentMethod,
        string? userId,
        CancellationToken cancellationToken)
    {
        var order = await db.OrderHeaders.AsNoTracking()
            .FirstOrDefaultAsync(o => o.CheckoutKey == key, cancellationToken);
        if (order is null)
            return null;

        if (!IsSameOrder(order, request, paymentMethod, userId))
            throw new InvalidOperationException("This order was already placed with other details. Please refresh the page and try again.");

        if (order.OrderStatus == OrderStatuses.Cancelled)
        {
            await ForgetAsync(order.Id, cancellationToken);
            return null;
        }

        var saved = await cache.GetStringAsync(CacheKey(order.Id), cancellationToken);
        var payment = saved is null ? null : JsonSerializer.Deserialize<Payment>(saved);
        var awaitsPayment = paymentMethod != PaymentMethods.Cod
            && order.OrderStatus == OrderStatuses.Pending
            && order.PaymentStatus == PaymentStatuses.Pending;

        if (awaitsPayment && payment is null)
        {
            if (clock.Now - order.OrderDate < StillStarting)
                throw new InvalidOperationException("Your order is already being placed. Please wait a moment and try again.");
            await ForgetAsync(order.Id, cancellationToken);
            return null;
        }

        return Answer(order, payment, awaitsPayment);
    }

    public async Task<CreateOrderResponse> RememberAsync(
        OrderHeader order,
        PaymentInitiationResult? started,
        bool accountCreated,
        bool accountLinked,
        CancellationToken cancellationToken)
    {
        var payment = new Payment(started?.SessionId, started?.RedirectUrl, accountCreated, accountLinked);
        if (order.CheckoutKey is not null)
        {
            await cache.SetStringAsync(
                CacheKey(order.Id),
                JsonSerializer.Serialize(payment),
                new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = PaymentKept },
                cancellationToken);
        }

        return Answer(order, payment, started is not null);
    }

    /// <summary>This order cannot be paid any more, so its key may place a new one.</summary>
    public Task ForgetAsync(int orderId, CancellationToken cancellationToken) =>
        db.OrderHeaders
            .Where(o => o.Id == orderId)
            .ExecuteUpdateAsync(s => s.SetProperty(o => o.CheckoutKey, (string?)null), cancellationToken);

    /// <summary>Whether the caller is the signed-in owner or holds a key this order gave out.</summary>
    public async Task<bool> MaySeePaymentAsync(
        int orderId, string? userId, CompletePaymentRequest proof, CancellationToken cancellationToken)
    {
        if (paymentKeys.OpensOrder(orderId, proof.PaymentKey))
            return true;

        var owner = await db.OrderHeaders.AsNoTracking()
            .Where(o => o.Id == orderId)
            .Select(o => new { o.ApplicationUserId, o.Email })
            .FirstOrDefaultAsync(cancellationToken);
        return owner is not null
            && ((!string.IsNullOrEmpty(userId) && owner.ApplicationUserId == userId)
                || accessTokens.IsValid(orderId, owner.ApplicationUserId, owner.Email, proof.AccessToken));
    }

    private CreateOrderResponse Answer(OrderHeader order, Payment? payment, bool requiresPayment) => new()
    {
        OrderId = order.Id,
        OrderStatus = order.OrderStatus ?? OrderStatuses.Pending,
        PaymentStatus = order.PaymentStatus ?? PaymentStatuses.Pending,
        OrderTotal = order.OrderTotal,
        PaymentMethod = order.PaymentMethod,
        RequiresPaymentAction = requiresPayment,
        PaymentSessionId = requiresPayment ? payment?.SessionId : null,
        PaymentRedirectUrl = requiresPayment ? payment?.RedirectUrl : null,
        AccountCreated = payment?.AccountCreated ?? false,
        AccountLinked = payment?.AccountLinked ?? false,
        AccessToken = accessTokens.Create(order.Id, order.ApplicationUserId, order.Email),
        PaymentKey = paymentKeys.ForOrder(order.Id)
    };

    private static bool IsSameOrder(OrderHeader order, CreateOrderRequest request, string paymentMethod, string? userId) =>
        (userId is null || order.ApplicationUserId == userId)
        && string.Equals(order.Email, request.Email.Trim(), StringComparison.OrdinalIgnoreCase)
        && order.PaymentMethod == paymentMethod
        && order.Name == request.Name.Trim()
        && order.PhoneNumber == request.PhoneNumber.Trim()
        && order.StreetAddress == request.StreetAddress.Trim()
        && (request.ExpectedTotal is not { } total || Math.Abs(total - order.OrderTotal) < 0.01m);

    private static string CacheKey(int orderId) => $"checkout-payment:{orderId}";
}
