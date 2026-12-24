namespace IdealWeightNutrition.Application.Abstractions;

/// <summary>
/// The key a browser gets when it places an order or buys a service. With it, and without signing in,
/// it can ask whether that payment arrived. The number in the address is easy to guess; the key is not.
/// </summary>
public interface IPaymentKeyService
{
    string ForOrder(int orderId);
    string ForServicePurchase(int purchaseId);
    bool OpensOrder(int orderId, string? key);
    bool OpensServicePurchase(int purchaseId, string? key);
}
