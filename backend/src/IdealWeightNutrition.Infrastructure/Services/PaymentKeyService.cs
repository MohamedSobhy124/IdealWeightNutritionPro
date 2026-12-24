using System.Security.Cryptography;
using IdealWeightNutrition.Application.Abstractions;
using Microsoft.AspNetCore.DataProtection;

namespace IdealWeightNutrition.Infrastructure.Services;

internal sealed class PaymentKeyService(IDataProtectionProvider dataProtection) : IPaymentKeyService
{
    private readonly IDataProtector _protector = dataProtection.CreateProtector("IWN.PaymentStatus.v1");

    public string ForOrder(int orderId) => _protector.Protect($"order|{orderId}");

    public string ForServicePurchase(int purchaseId) => _protector.Protect($"service|{purchaseId}");

    public bool OpensOrder(int orderId, string? key) => Opens($"order|{orderId}", key);

    public bool OpensServicePurchase(int purchaseId, string? key) => Opens($"service|{purchaseId}", key);

    private bool Opens(string expected, string? key)
    {
        if (string.IsNullOrWhiteSpace(key))
            return false;

        try
        {
            return _protector.Unprotect(key.Trim()) == expected;
        }
        catch (CryptographicException)
        {
            return false;
        }
    }
}
