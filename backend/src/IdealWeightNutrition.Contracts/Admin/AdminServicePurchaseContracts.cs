namespace IdealWeightNutrition.Contracts.Admin;

public class AdminServicePurchaseListItemDto
{
    public required int Id { get; init; }
    public required int ServiceSubscriptionId { get; init; }
    public required string ServiceTitle { get; init; }
    public string? ServiceTitleAr { get; init; }
    public required string CustomerName { get; init; }
    public string? Email { get; init; }
    public string? Phone { get; init; }
    public required decimal TotalAmount { get; init; }
    /// <summary>Zero until the payment is confirmed.</summary>
    public required decimal AmountPaid { get; init; }
    /// <summary>What the customer is asked to pay online: all of it, or a first part for a service in the store.</summary>
    public required decimal AmountRequested { get; init; }
    /// <summary>Already taken off <see cref="TotalAmount"/>.</summary>
    public required decimal DiscountAmount { get; init; }
    public required decimal VatAmount { get; init; }
    public required string PaymentStatus { get; init; }
    public required string ServiceStatus { get; init; }
    public required DateTime PurchaseDate { get; init; }
}

public sealed class AdminServicePurchaseDetailDto : AdminServicePurchaseListItemDto
{
    public int? ServiceOfferId { get; init; }
    public string? PaymentIntentId { get; init; }
    public string? SessionId { get; init; }
    /// <summary>The number to look this payment up by in the payment provider's portal.</summary>
    public string? GatewayReference { get; init; }
    /// <summary>Set while the payment provider neither confirms nor refuses the payment.</summary>
    public DateTime? PaymentUnconfirmedSince { get; init; }
    public string? OfferSummary { get; init; }
    public bool IsGuest { get; init; }
}

public sealed class AdminServicePurchaseListResponse
{
    public required IReadOnlyList<AdminServicePurchaseListItemDto> Items { get; init; }
    public required int TotalCount { get; init; }
    public required int Page { get; init; }
    public required int PageSize { get; init; }
}

public sealed class AdminServicePurchaseQuery
{
    public string? PaymentStatus { get; init; }
    public string? ServiceStatus { get; init; }
    public DateTime? DateFrom { get; init; }
    public DateTime? DateTo { get; init; }
    public string? Search { get; init; }
    /// <summary>"id" or "totalAmount"; anything else lists the newest first.</summary>
    public string? Sort { get; init; }
    public string? Dir { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 25;
}

public sealed class UpdateAdminServicePurchaseRequest
{
    public string? PaymentStatus { get; init; }
    public string? ServiceStatus { get; init; }
    /// <summary>Only saved for a purchase that is, or now becomes, paid.</summary>
    public decimal? AmountPaid { get; init; }
}

public sealed class AdminServicePurchaseActionResponse
{
    public required int PurchaseId { get; init; }
    public required string PaymentStatus { get; init; }
    public required string ServiceStatus { get; init; }
    public required decimal AmountPaid { get; init; }
    public required string Message { get; init; }
}
