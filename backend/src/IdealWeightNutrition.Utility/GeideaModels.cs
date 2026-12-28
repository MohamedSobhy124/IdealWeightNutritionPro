namespace IdealWeightNutrition.Utility;

/// <summary>A card payment to start at Geidea.</summary>
public sealed class GeideaPaymentRequest
{
    public required decimal Amount { get; init; }
    /// <summary>Our number for what is paid.</summary>
    public required string OrderId { get; init; }
    public required string CustomerEmail { get; init; }
    public required string CustomerPhone { get; init; }
    /// <summary>Geidea reports the result here (POST) and sends the customer back to it (GET).</summary>
    public required string ReturnUrl { get; init; }
}

public sealed class GeideaPaymentResponse
{
    public bool Success { get; init; }
    public string? Message { get; init; }
    public string? SessionId { get; init; }
    public string? PaymentUrl { get; init; }
}

public sealed class GeideaPaymentStatusResponse
{
    /// <summary>Geidea knows a payment under our reference; <see cref="IsPaid"/> says what became of it.</summary>
    public bool Success { get; init; }
    /// <summary>Geidea gave a usable answer. When false, nothing is known about the payment.</summary>
    public bool Answered { get; init; }
    /// <summary>Geidea says it has no payment under this reference.</summary>
    public bool NotFound { get; init; }
    public string? Message { get; init; }
    public string? Status { get; init; }
    /// <summary>Geidea's own id for this order. Refunds and cancels need it.</summary>
    public string? GeideaOrderId { get; init; }
    public bool IsPaid { get; init; }
    /// <summary>Null when Geidea did not name an amount.</summary>
    public decimal? PaidAmount { get; init; }
}
