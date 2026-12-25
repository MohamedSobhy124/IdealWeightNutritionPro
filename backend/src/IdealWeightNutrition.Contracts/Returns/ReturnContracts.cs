using IdealWeightNutrition.Contracts.Orders;

namespace IdealWeightNutrition.Contracts.Returns;

public sealed class CreateReturnItemRequest
{
    public int OrderDetailId { get; init; }
    public int Quantity { get; init; }
    public string? ItemReason { get; init; }
    public string? ItemCondition { get; init; }
}

public sealed class CreateReturnRequest
{
    public int OrderId { get; init; }
    /// <summary>Guest orders only: the secure order-access token from the order email link.</summary>
    public string? AccessToken { get; init; }
    public required string Reason { get; init; }
    public string? AdditionalNotes { get; init; }
    public required IReadOnlyList<CreateReturnItemRequest> Items { get; init; }
}

public sealed class ReturnItemDto
{
    public required int Id { get; init; }
    public required int OrderDetailId { get; init; }
    public required int ProductId { get; init; }
    public required string ProductTitle { get; init; }
    /// <summary>The Arabic name, when the product has one.</summary>
    public string? ProductTitleAr { get; init; }
    public string? VariantName { get; init; }
    public string? VariantNameAr { get; init; }
    /// <summary>Set when a combo was bought; the product fields then hold its first product.</summary>
    public string? ComboName { get; init; }
    public string? ComboNameAr { get; init; }
    /// <summary>What one combo contains, as the combo is set up now.</summary>
    public IReadOnlyList<OrderLineContentDto> Contents { get; init; } = [];
    public required int Quantity { get; init; }
    public required decimal ReturnPrice { get; init; }
    public string? ItemReason { get; init; }
    public string? ItemCondition { get; init; }
}

public sealed class ReturnRequestDto
{
    public required int Id { get; init; }
    public required int OrderId { get; init; }
    public required string Status { get; init; }
    public required DateTime RequestDate { get; init; }
    public required string Reason { get; init; }
    public string? AdditionalNotes { get; init; }
    public string? RejectionReason { get; init; }
    public decimal? RefundAmount { get; init; }
    /// <summary>The promo discount already taken off <see cref="RefundAmount"/>. Null when there is none.</summary>
    public decimal? PromoDiscount { get; init; }
    public string? RefundStatus { get; init; }
    public required IReadOnlyList<ReturnItemDto> Items { get; init; }
    /// <summary>Admin only: what can still be refunded on the order.</summary>
    public decimal? OrderRefundableAmount { get; init; }
    /// <summary>Admin only: false when the refund can only be recorded, for example cash on delivery.</summary>
    public bool? CanSendRefund { get; init; }
    /// <summary>Admin only: the money for this return is already back with the customer, but the return is not completed.</summary>
    public decimal? RefundedAmount { get; init; }
}

public sealed class ReturnListItemDto
{
    public required int Id { get; init; }
    public required int OrderId { get; init; }
    public required string Status { get; init; }
    public required DateTime RequestDate { get; init; }
    public string? CustomerEmail { get; init; }
    public decimal? RefundAmount { get; init; }
}

public sealed class ApproveReturnRequest
{
    public string? AdminNotes { get; init; }
    public string? ReturnTrackingNumber { get; init; }
    public string? ReturnCarrier { get; init; }
}

public sealed class RejectReturnRequest
{
    public required string RejectionReason { get; init; }
    public string? AdminNotes { get; init; }
}

public sealed class CompleteReturnRequest
{
    /// <summary>
    /// True sends the money through the payment gateway. False records a refund already made another
    /// way; <see cref="RefundTransactionId"/> is then required, except for cash on delivery.
    /// </summary>
    public bool SendRefund { get; init; }
    /// <summary>Defaults to the amount of the return, up to what is left to refund.</summary>
    public decimal? RefundAmount { get; init; }
    public string? RefundTransactionId { get; init; }
}

public sealed class CancelReturnRequest
{
    public string? Reason { get; init; }
    public string? AdminNotes { get; init; }
}

public sealed class RefundOrderRequest
{
    public decimal RefundAmount { get; init; }
    public string? Reason { get; init; }
    /// <summary>The money was already given back another way: record it, send nothing.</summary>
    public bool RecordOnly { get; init; }
    /// <summary>Required with <see cref="RecordOnly"/> on online orders.</summary>
    public string? Reference { get; init; }
    /// <summary>Put shipped goods back in stock when this completes the refund.</summary>
    public bool Restock { get; init; }
    /// <summary>One value per click: the same request sent twice makes one refund.</summary>
    public string? RequestKey { get; init; }
}

public sealed class ResolveRefundRequest
{
    public bool WasSent { get; init; }
    public string? Reference { get; init; }
}

public sealed class RefundOrderResponse
{
    public required int OrderId { get; init; }
    public required string OrderStatus { get; init; }
    public required string PaymentStatus { get; init; }
    public required decimal RefundAmount { get; init; }
    public string? GatewayRefundId { get; init; }
    public required string Message { get; init; }
}

public sealed class ReturnActionResponse
{
    public required int ReturnId { get; init; }
    public required string Status { get; init; }
    public required string Message { get; init; }
}
