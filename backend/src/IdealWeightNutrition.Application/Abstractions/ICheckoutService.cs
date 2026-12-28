namespace IdealWeightNutrition.Application.Abstractions;

public interface IOtpService
{
    /// <summary>
    /// Generates and stores a new code for the email/purpose, enforcing the send cooldown and hourly cap.
    /// </summary>
    Task<OtpIssueResult> IssueOtpAsync(string email, OtpPurpose purpose, CancellationToken cancellationToken = default);

    /// <summary>Removes a pending (unverified) code, e.g. when the email carrying it could not be sent.</summary>
    Task DiscardOtpAsync(string email, OtpPurpose purpose, CancellationToken cancellationToken = default);

    Task<OtpVerificationResult> VerifyOtpAsync(string email, string otp, OtpPurpose purpose, CancellationToken cancellationToken = default);

    /// <summary>Read-only check that the email was verified for this purpose and the verification is unused.</summary>
    Task<bool> IsEmailVerifiedAsync(string email, OtpPurpose purpose, CancellationToken cancellationToken = default);

    /// <summary>Uses up a verification so it cannot back a second registration/order. Returns whether one existed.</summary>
    Task<bool> ConsumeVerificationAsync(string email, OtpPurpose purpose, CancellationToken cancellationToken = default);
}

public sealed class OtpVerificationResult
{
    public bool IsValid { get; init; }
    public string? Message { get; init; }
}

public sealed class OtpIssueResult
{
    public bool Succeeded { get; init; }
    public string? Otp { get; init; }
    public int RetryAfterSeconds { get; init; }
    public string? Message { get; init; }
}

/// <summary>
/// Raised when a verification code cannot be sent (rate limited or email delivery failed).
/// Mapped to <see cref="StatusCode"/> (429 / 503) with a Retry-After header by the API.
/// Deliberately not an <see cref="InvalidOperationException"/> so it is not turned into a 400.
/// </summary>
public sealed class OtpSendException(string message, int statusCode, int retryAfterSeconds = 0) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
    public int RetryAfterSeconds { get; } = retryAfterSeconds;
}

public interface ICheckoutService
{
    Task<IReadOnlyList<Contracts.Checkout.CityDto>> ListCitiesAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Contracts.Checkout.RemoteAreaDto>> ListRemoteAreasAsync(int cityId, CancellationToken cancellationToken = default);
    Task<Contracts.Checkout.ShippingQuoteResponse> GetShippingQuoteAsync(
        string? userId,
        string? guestCartId,
        Contracts.Checkout.ShippingQuoteRequest request,
        CancellationToken cancellationToken = default);
    Task RequestCheckoutOtpAsync(string email, CancellationToken cancellationToken = default);
    /// <summary>Whether a guest must confirm an email code (not if it ordered before) and whether an account uses it.</summary>
    Task<Contracts.Checkout.CheckoutEmailStatusResponse> GetCheckoutEmailStatusAsync(string email, CancellationToken cancellationToken = default);
    Task<OtpVerificationResult> VerifyCheckoutOtpAsync(string email, string otp, CancellationToken cancellationToken = default);
    /// <summary>
    /// The methods this customer may pay with for <paramref name="orderTotal"/>. Cash on delivery is
    /// offered only to company accounts, which cannot pay online.
    /// </summary>
    Task<Contracts.Checkout.PaymentMethodsResponse> GetPaymentMethodsAsync(
        decimal orderTotal,
        string? userId,
        CancellationToken cancellationToken = default);
    /// <summary>Null when the caller did not show that the order is theirs, or it does not exist.</summary>
    Task<Contracts.Checkout.CompletePaymentResponse?> CompletePaymentAsync(
        int orderId,
        string? userId,
        string? guestCartId,
        Contracts.Checkout.CompletePaymentRequest proof,
        CancellationToken cancellationToken = default);
    Task<Contracts.Checkout.CreateOrderResponse> CreateOrderAsync(
        string? userId,
        string? guestCartId,
        Contracts.Checkout.CreateOrderRequest request,
        CancellationToken cancellationToken = default);
}
