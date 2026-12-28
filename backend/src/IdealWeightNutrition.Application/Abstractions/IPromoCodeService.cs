using IdealWeightNutrition.Contracts.Cart;

namespace IdealWeightNutrition.Application.Abstractions;

/// <summary>The one place that decides whether a promo code may be used, for products and services.</summary>
public interface IPromoCodeService
{
    Task<PromoValidationResult> ValidateAndCalculateAsync(
        string code,
        IReadOnlyList<PromoCartLine> lines,
        PromoCustomer customer,
        CancellationToken cancellationToken = default);

    Task<PromoValidationResult> ValidateForServiceAsync(
        string code,
        PromoServiceLine service,
        PromoCustomer customer,
        CancellationToken cancellationToken = default);

    /// <summary>Throws <see cref="PromoCodeLimitException"/> when this customer cannot use the code any more.</summary>
    Task EnsureWithinLimitsAsync(int promoCodeId, PromoCustomer customer, CancellationToken cancellationToken = default);

    /// <summary>
    /// Takes one use of the code for an order or purchase that is being placed, so that two unpaid
    /// orders cannot hold the same last use. Call it inside the transaction that creates the order.
    /// Throws <see cref="PromoCodeLimitException"/> when no use is left.
    /// </summary>
    Task ReserveUsageAsync(int promoCodeId, PromoUse use, PromoCustomer customer, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records the use of an order or purchase that has been paid. Safe to call more than once. A
    /// payment is never refused here: false means that it went over the limits of the code.
    /// </summary>
    Task<bool> RecordUsageAsync(int promoCodeId, PromoUse use, PromoCustomer customer, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gives back the use of an order or purchase that was cancelled, refunded or never paid, so it no
    /// longer counts towards the code's limits. Returns how many uses were released.
    /// </summary>
    Task<int> ReleaseUsageAsync(PromoUse use, CancellationToken cancellationToken = default);
}

/// <summary>The service that a code is used on.</summary>
/// <param name="ListPrice">Without any offer.</param>
/// <param name="Price">With the offer that everyone gets.</param>
/// <param name="PricesWithCode">The price with an offer that needs a code, by the id of that code.</param>
public sealed record PromoServiceLine(
    int Id, decimal ListPrice, decimal Price, IReadOnlyDictionary<int, decimal> PricesWithCode);

/// <summary>Who is using a code. A guest is known by email.</summary>
/// <param name="EmailVerified">The customer proved that the email is theirs.</param>
/// <param name="OwnOrderIds">A guest's own unpaid orders, known from their cart.</param>
public sealed record PromoCustomer(
    string? UserId,
    string? Email = null,
    bool EmailVerified = false,
    IReadOnlyList<int>? OwnOrderIds = null);

/// <summary>What a code was used on: an order or a service purchase.</summary>
public sealed record PromoUse
{
    public int? OrderId { get; private init; }
    public int? ServicePurchaseId { get; private init; }

    public static PromoUse ForOrder(int orderId) => new() { OrderId = orderId };
    public static PromoUse ForService(int servicePurchaseId) => new() { ServicePurchaseId = servicePurchaseId };
}

/// <summary>The code is valid, but it was already used as often as it may be.</summary>
public sealed class PromoCodeLimitException(string message) : InvalidOperationException(message);

public sealed class PromoCartLine
{
    public required int ProductId { get; init; }
    public int? ProductVariantId { get; init; }
    public int? FlashSaleItemId { get; init; }
    public int? ComboOfferId { get; init; }
    public required decimal UnitPrice { get; init; }
    public required int Quantity { get; init; }
    public required decimal ListPrice { get; init; }
    public required decimal ProductListPrice { get; init; }
}
