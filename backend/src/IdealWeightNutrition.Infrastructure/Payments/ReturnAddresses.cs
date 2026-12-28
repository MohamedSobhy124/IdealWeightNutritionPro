using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Domain.Checkout;
using IdealWeightNutrition.Domain.Services;

namespace IdealWeightNutrition.Infrastructure.Payments;

/// <summary>Where a gateway sends the customer back to.</summary>
internal static class ReturnAddresses
{
    /// <summary>
    /// A guest's own access token travels with the address from the moment the payment starts, so the
    /// return endpoint never has to issue one.
    /// </summary>
    public static string ReturnAddress(
        this IOrderAccessTokenService tokens,
        string baseUrl,
        string path,
        OrderHeader order,
        string? status = null)
    {
        var address = WithStatus($"{baseUrl}{path}?orderId={order.Id}", status);
        var token = tokens.Create(order.Id, order.ApplicationUserId, order.Email);
        return token is null ? address : $"{address}&token={Uri.EscapeDataString(token)}";
    }

    public static string ForPurchase(string baseUrl, ServicePurchase purchase, string? status = null) =>
        WithStatus($"{baseUrl}{GatewayPaths.ServiceReturn}?purchaseId={purchase.Id}", status);

    private static string WithStatus(string address, string? status) =>
        status is null ? address : $"{address}&status={status}";
}
