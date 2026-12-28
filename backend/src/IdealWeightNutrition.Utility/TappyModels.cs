namespace IdealWeightNutrition.Utility;

/// <summary>A payment to start at Tabby.</summary>
public sealed class TappyPaymentRequest
{
    public required decimal Amount { get; init; }
    /// <summary>Our number for what is paid.</summary>
    public required string OrderId { get; init; }
    public required string Description { get; init; }
    public required string CustomerName { get; init; }
    public required string CustomerEmail { get; init; }
    public required string CustomerPhone { get; init; }
    public required string ShippingCity { get; init; }
    public required string ShippingAddress { get; init; }
    public required string ShippingPostalCode { get; init; }
    public decimal Discount { get; init; }
    public required IReadOnlyList<TabbyOrderItem> Items { get; init; }
    public required string ReturnUrl { get; init; }
    public required string CancelUrl { get; init; }
}

public sealed record TabbyOrderItem(
    int Id,
    string Title,
    string Description,
    int Quantity,
    decimal UnitPrice,
    string ImageUrl,
    string ProductUrl,
    string Category);

public sealed class TappyPaymentResponse
{
    public bool Success { get; init; }
    public string? Message { get; init; }
    public string? PaymentUrl { get; init; }
    public string? PaymentId { get; init; }
    /// <summary>Tabby does not offer this customer a payment; <see cref="Message"/> is meant for them.</summary>
    public bool IsRejected { get; init; }
    /// <summary>Tabby's own code for the refusal, for the log.</summary>
    public string? RejectionReason { get; init; }
}

public sealed class TappyPaymentStatusResponse
{
    public bool Success { get; init; }
    /// <summary>Tabby says it has no such payment (not just "no answer").</summary>
    public bool NotFound { get; init; }
    public string? Message { get; init; }
    public string? PaymentId { get; init; }
    public string? Status { get; init; }
    /// <summary>The customer has paid. Tabby may still have to hand the money over, see <see cref="IsCaptured"/>.</summary>
    public bool IsPaid { get; init; }
    /// <summary>The payment was taken, so from now on it can only be refunded.</summary>
    public bool IsCaptured { get; init; }
    /// <summary>Closed without taking anything: the customer pays nothing.</summary>
    public bool IsCancelled { get; init; }
    public decimal? Amount { get; init; }
    /// <summary>Our number the payment was created for.</summary>
    public string? OrderReferenceId { get; init; }
}
