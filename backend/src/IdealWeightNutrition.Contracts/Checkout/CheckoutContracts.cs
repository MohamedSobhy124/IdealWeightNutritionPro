namespace IdealWeightNutrition.Contracts.Checkout;

public sealed class CityDto
{
    public required int Id { get; init; }
    public required string Name { get; init; }
    public string? NameAr { get; init; }
    public required string Emirate { get; init; }
    public required decimal DeliveryCharge { get; init; }
}

public sealed class RemoteAreaDto
{
    public required int Id { get; init; }
    public required int CityId { get; init; }
    public required string Name { get; init; }
    public string? NameAr { get; init; }
    public required decimal DeliveryCharge { get; init; }
}

public sealed class ShippingQuoteRequest
{
    public int CityId { get; init; }
    public int? RemoteAreaId { get; init; }
}

public sealed class ShippingQuoteResponse
{
    public required decimal Subtotal { get; init; }
    public decimal Discount { get; init; }
    public required decimal Shipping { get; init; }
    public required decimal Total { get; init; }
    public required string CityName { get; init; }
    public string? AreaName { get; init; }

    /// <summary>Delivery charge before any free-delivery rule (city or remote-area charge).</summary>
    public decimal BaseShipping { get; init; }
    /// <summary>The order currently ships for free.</summary>
    public bool IsFreeDelivery { get; init; }
    /// <summary>Every item in the cart allows free delivery, so a threshold applies.</summary>
    public bool FreeDeliveryAvailable { get; init; }
    /// <summary>Subtotal (before promo discount) needed for free delivery; null when not available.</summary>
    public decimal? FreeDeliveryThreshold { get; init; }
    /// <summary>How much more subtotal unlocks free delivery; 0 when already free or not available.</summary>
    public decimal AmountRemainingForFreeDelivery { get; init; }
}

public sealed class CheckoutOtpRequest
{
    public required string Email { get; init; }
}

public sealed class CheckoutEmailStatusResponse
{
    /// <summary>True when this email must confirm a one-time code before ordering.</summary>
    public bool VerificationRequired { get; init; }

    /// <summary>
    /// A registered account already uses this email: offer sign-in or linking, not a new account. Only
    /// told once the email was confirmed with a code, so nobody can test which emails have an account.
    /// </summary>
    public bool AccountExists { get; init; }
}

public sealed class VerifyCheckoutOtpRequest
{
    public required string Email { get; init; }
    public required string Otp { get; init; }
}

public sealed class CreateOrderRequest
{
    public required string Name { get; init; }
    public required string Email { get; init; }
    public required string PhoneNumber { get; init; }
    public required string StreetAddress { get; init; }
    public required int CityId { get; init; }
    public int? RemoteAreaId { get; init; }
    public string State { get; init; } = "UAE";
    public string PostalCode { get; init; } = "00000";
    public string? Otp { get; init; }
    public required string PaymentMethod { get; init; }
    public bool CreateAccountForGuest { get; init; }

    /// <summary>Guest asked to attach this order to the existing account for their email (needs the email code).</summary>
    public bool LinkToExistingAccount { get; init; }

    /// <summary>The total the customer was shown. The order is refused when the real one is different.</summary>
    public decimal? ExpectedTotal { get; init; }

    /// <summary>
    /// A random value for this order (16 to 64 letters, digits or dashes). Sending the same order again
    /// with the same key returns the order that was already placed.
    /// </summary>
    public string? CheckoutKey { get; init; }
}

public sealed class CreateOrderResponse
{
    public required int OrderId { get; init; }
    public required string OrderStatus { get; init; }
    public required string PaymentStatus { get; init; }
    public required decimal OrderTotal { get; init; }
    public string? PaymentMethod { get; init; }
    public bool RequiresPaymentAction { get; init; }
    public string? PaymentSessionId { get; init; }
    public string? PaymentRedirectUrl { get; init; }
    public bool AccountCreated { get; init; }
    public bool AccountLinked { get; init; }

    /// <summary>Guest orders only: secure token for viewing the order (same as the emailed link).</summary>
    public string? AccessToken { get; init; }

    /// <summary>Lets this browser ask whether the payment arrived, signed in or not.</summary>
    public string? PaymentKey { get; init; }
}

/// <summary>Proof that the caller placed the order: one of the two keys. The signed-in owner needs neither.</summary>
public sealed class CompletePaymentRequest
{
    public string? PaymentKey { get; init; }
    public string? AccessToken { get; init; }
}
