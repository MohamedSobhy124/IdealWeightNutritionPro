namespace IdealWeightNutrition.Utility;

/// <summary>A payment to start at Tamara. All amounts are in the currency of the settings.</summary>
public sealed class TamaraPaymentRequest
{
    public required string OrderReferenceId { get; init; }
    public required string Description { get; init; }
    public required decimal TotalAmount { get; init; }
    public (string Name, decimal Amount)? Discount { get; init; }
    public required TamaraCustomer Customer { get; init; }
    public required IReadOnlyList<TamaraItem> Items { get; init; }
    public required string SuccessUrl { get; init; }
    public required string FailureUrl { get; init; }
    public required string CancelUrl { get; init; }
    public required string NotificationUrl { get; init; }
}

/// <summary>Who pays, with the one address that is used for both billing and shipping.</summary>
public sealed record TamaraCustomer(
    string FirstName,
    string LastName,
    string PhoneNumber,
    string Email,
    string Street,
    string City,
    string Region,
    string PostalCode);

/// <param name="Type">"Physical" or "Digital".</param>
public sealed record TamaraItem(int Id, string Type, string Name, int Quantity, decimal UnitPrice);

/// <summary>Tells Tamara that an order was shipped, so that it pays for it.</summary>
public sealed record TamaraCapture(
    decimal TotalAmount,
    decimal? Discount,
    IReadOnlyList<TamaraItem> Items,
    string Carrier,
    DateTime ShippedAt);

public sealed class TamaraPaymentResponse
{
    public bool Success { get; init; }
    public string? Message { get; init; }
    public string? CheckoutUrl { get; init; }
    public string? OrderId { get; init; }
    public string? CheckoutId { get; init; }
}

public sealed class TamaraOrderDetailsResponse
{
    public bool Success { get; init; }
    /// <summary>Tamara says it has no such order (not just "no answer").</summary>
    public bool NotFound { get; init; }
    public string? Message { get; init; }
    public string? OrderId { get; init; }
    /// <summary>Our number the Tamara order was created with.</summary>
    public string? OrderReferenceId { get; init; }
    public string? Status { get; init; }
    public decimal? TotalAmount { get; init; }
}
