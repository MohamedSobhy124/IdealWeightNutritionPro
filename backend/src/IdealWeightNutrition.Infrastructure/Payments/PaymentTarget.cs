using IdealWeightNutrition.Domain.Checkout;
using IdealWeightNutrition.Domain.Services;

namespace IdealWeightNutrition.Infrastructure.Payments;

/// <summary>What a customer pays for at a gateway: a product order or a service purchase.</summary>
/// <param name="Reference">The number the gateway knows it by.</param>
/// <param name="HasOwnReference">
/// False for a service purchase from before <see cref="GatewayReference"/>: it shares its number with an
/// order, so a payment that is only named in the return address proves nothing.
/// </param>
internal sealed record PaymentTarget(string Kind, int Id, string Reference, bool HasOwnReference, decimal Amount)
{
    public static PaymentTarget For(OrderHeader order) =>
        new("order", order.Id, order.Id.ToString(), true, order.OrderTotal);

    public static PaymentTarget For(ServicePurchase purchase) =>
        new(
            "service purchase",
            purchase.Id,
            purchase.GatewayReference ?? purchase.Id.ToString(),
            purchase.GatewayReference is not null,
            purchase.AmountPaid);
}
