namespace IdealWeightNutrition.Contracts.Services;

public sealed class ServiceCheckoutQuoteRequest
{
    public required int ServiceId { get; init; }
    /// <summary>Not needed: the best running offer is always applied.</summary>
    public int? OfferId { get; init; }
    public string? PromoCode { get; init; }
    public decimal? CustomAmount { get; init; }
}

public sealed class ServiceCheckoutQuoteResponse
{
    public required int ServiceId { get; init; }
    public required string ServiceTitle { get; init; }
    public string? ServiceTitleAr { get; init; }
    public required decimal ListPrice { get; init; }
    public decimal DiscountAmount { get; init; }
    public required decimal TotalAmount { get; init; }
    public required decimal AmountToPay { get; init; }
    public decimal? MinPaymentAmount { get; init; }
    public bool IsFree { get; init; }
    public required string ServiceType { get; init; }
    public int? AppliedOfferId { get; init; }
    public string? AppliedPromoCode { get; init; }
    public string? PromoMessage { get; init; }
}

public sealed class CreateServicePurchaseRequest
{
    public required string Name { get; init; }
    public required string Email { get; init; }
    public required string PhoneNumber { get; init; }
    public int? OfferId { get; init; }
    public string? PromoCode { get; init; }
    public decimal? CustomAmount { get; init; }
    public string? Otp { get; init; }
    public required string PaymentMethod { get; init; }
    public bool CreateAccountForGuest { get; init; }

    /// <summary>Guest asked to attach this purchase to the existing account for their email.</summary>
    public bool LinkToExistingAccount { get; init; }

    /// <summary>The amount the customer was shown. The purchase is refused when the real one is different.</summary>
    public decimal? ExpectedAmount { get; init; }
}

public sealed class CreateServicePurchaseResponse
{
    public required int PurchaseId { get; init; }
    public required string PaymentStatus { get; init; }
    public required decimal AmountPaid { get; init; }
    public string? PaymentMethod { get; init; }
    public bool RequiresPaymentAction { get; init; }
    public string? PaymentSessionId { get; init; }
    public string? PaymentRedirectUrl { get; init; }
    public bool IsPaid { get; init; }
    public bool AccountCreated { get; init; }
    public bool AccountLinked { get; init; }

    /// <summary>Lets this browser ask whether the payment arrived, signed in or not.</summary>
    public string? PaymentKey { get; init; }
}

/// <summary>Proof that the caller made the purchase. The signed-in owner does not need it.</summary>
public sealed class CompleteServicePaymentRequest
{
    public string? PaymentKey { get; init; }
}

public sealed class CompleteServicePaymentResponse
{
    public required int PurchaseId { get; init; }
    public required string PaymentStatus { get; init; }
    public required bool IsPaid { get; init; }
    public string? Message { get; init; }
}
