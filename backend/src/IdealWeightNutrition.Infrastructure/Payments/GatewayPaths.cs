namespace IdealWeightNutrition.Infrastructure.Payments;

/// <summary>
/// The addresses the old MVC shop gave Geidea, Tabby and Tamara. They are registered in the
/// gateways' own portals, so they must not change. The storefront hands them over to the API
/// (frontend/src/gateway-paths.ts and frontend/deploy/smarterasp/web.config): keep all three in step.
/// </summary>
public static class GatewayPaths
{
    public const string GeideaCallback = "/Customer/Cart/GeideaCallback";
    public const string TabbyReturn = "/customer/cart/TappyCallback";
    public const string TamaraReturn = "/customer/cart/TamaraCallback";
    public const string TamaraWebhook = "/customer/cart/TamaraWebhook";
    public const string TamaraNotification = "/customer/cart/TamaraNotification";

    /// <summary>Service purchases, for every gateway.</summary>
    public const string ServiceReturn = "/customer/servicesubscription/paymentsuccess";
}
