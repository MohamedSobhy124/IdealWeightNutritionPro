using IdealWeightNutrition.Contracts.Checkout;
using IdealWeightNutrition.Contracts.Services;

namespace IdealWeightNutrition.Application.Abstractions;

public interface IServiceCheckoutService
{
    Task<ServiceCheckoutQuoteResponse> GetQuoteAsync(
        string? userId,
        ServiceCheckoutQuoteRequest request,
        CancellationToken cancellationToken = default);

    Task RequestCheckoutOtpAsync(string email, CancellationToken cancellationToken = default);

    /// <summary>Guests always confirm a code here; this reports whether a registered account uses the email.</summary>
    Task<CheckoutEmailStatusResponse> GetCheckoutEmailStatusAsync(string email, CancellationToken cancellationToken = default);

    Task<OtpVerificationResult> VerifyCheckoutOtpAsync(
        string email,
        string otp,
        CancellationToken cancellationToken = default);

    Task<PaymentMethodsResponse> GetPaymentMethodsAsync(
        decimal amountToPay,
        CancellationToken cancellationToken = default);

    Task<CreateServicePurchaseResponse> CreatePurchaseAsync(
        int serviceId,
        string? userId,
        CreateServicePurchaseRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>Null when the caller did not show that the purchase is theirs, or it does not exist.</summary>
    Task<CompleteServicePaymentResponse?> CompletePaymentAsync(
        int purchaseId,
        string? userId,
        string? paymentKey,
        CancellationToken cancellationToken = default);
}
