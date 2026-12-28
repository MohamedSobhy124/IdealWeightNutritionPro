namespace IdealWeightNutrition.Contracts.Orders;

/// <summary>One product inside a combo.</summary>
public sealed class OrderLineContentDto
{
    public required int ProductId { get; init; }
    public required string Title { get; init; }
    /// <summary>The Arabic name, when the product has one.</summary>
    public string? TitleAr { get; init; }
    public string? VariantName { get; init; }
    public string? VariantNameAr { get; init; }
    public required int Quantity { get; init; }
}

public sealed class OrderLineDto
{
    public int? OrderDetailId { get; init; }
    public required int ProductId { get; init; }
    /// <summary>The variant bought (variable products), so "order again" can re-add the same option.</summary>
    public int? ProductVariantId { get; init; }
    public required string Title { get; init; }
    /// <summary>The Arabic name, when the product has one.</summary>
    public string? TitleAr { get; init; }
    public string? VariantName { get; init; }
    public string? VariantNameAr { get; init; }
    /// <summary>The combo bought, so "order again" can add it again.</summary>
    public int? ComboOfferId { get; init; }
    /// <summary>Set when a combo was bought; the product fields then hold its first product.</summary>
    public string? ComboName { get; init; }
    public string? ComboNameAr { get; init; }
    /// <summary>What one combo contains, as the combo is set up now.</summary>
    public IReadOnlyList<OrderLineContentDto> Contents { get; init; } = [];
    public required string Slug { get; init; }
    public required int Quantity { get; init; }
    public required decimal UnitPrice { get; init; }
    public required decimal LineTotal { get; init; }
    /// <summary>The part of the order's promo discount on this line. A return gives back the line without it.</summary>
    public decimal PromoDiscount { get; init; }
    /// <summary>Staff only: units that were already sold when the payment arrived.</summary>
    public int StockShort { get; init; }
}

public sealed class OrderSummaryDto
{
    public required int Id { get; init; }
    public required DateTime OrderDate { get; init; }
    public required string OrderStatus { get; init; }
    public required string PaymentStatus { get; init; }
    public required decimal OrderTotal { get; init; }
    /// <summary>True when the API will accept a return request for this order right now.</summary>
    public bool CanRequestReturn { get; init; }

    /// <summary>Last day a return can be requested (null when the order isn't shipped/delivered).</summary>
    public DateTime? ReturnDeadline { get; init; }
}

public sealed class OrderDto
{
    public required int Id { get; init; }
    public required DateTime OrderDate { get; init; }
    public required string OrderStatus { get; init; }
    public required string PaymentStatus { get; init; }
    public string? PaymentMethod { get; init; }
    public required decimal OrderTotal { get; init; }
    public decimal? OrderSubtotal { get; init; }
    public required decimal Shipping { get; init; }
    public required string Name { get; init; }
    public string? Email { get; init; }
    public required string PhoneNumber { get; init; }
    public required string StreetAddress { get; init; }
    public required string City { get; init; }
    public string? Area { get; init; }
    public required IReadOnlyList<OrderLineDto> Items { get; init; }
    /// <summary>True when the API will accept a return request for this order right now.</summary>
    public bool CanRequestReturn { get; init; }

    /// <summary>Last day a return can be requested (null when the order isn't shipped/delivered).</summary>
    public DateTime? ReturnDeadline { get; init; }
}

public sealed class TrackOrderRequest
{
    public int OrderId { get; init; }
    public required string Email { get; init; }
}

public sealed class TrackOrderResponse
{
    public required string Message { get; init; }
}

public sealed class AdminOrderListItemDto
{
    public required int Id { get; init; }
    public required DateTime OrderDate { get; init; }
    public required string CustomerName { get; init; }
    public string? Email { get; init; }
    public required string OrderStatus { get; init; }
    public required string PaymentStatus { get; init; }
    public required decimal OrderTotal { get; init; }
    public required string City { get; init; }
    public bool IsGuestOrder { get; init; }
}

public sealed class AdminOrderDetailDto
{
    public required int Id { get; init; }
    public required DateTime OrderDate { get; init; }
    public DateTime? ShippingDate { get; init; }
    public required string OrderStatus { get; init; }
    public required string PaymentStatus { get; init; }
    public string? PaymentMethod { get; init; }
    public required decimal OrderTotal { get; init; }
    public decimal? OrderSubtotal { get; init; }
    public decimal? DiscountAmount { get; init; }
    public string? PromoCodeText { get; init; }
    public required decimal Shipping { get; init; }
    public required string Name { get; init; }
    public string? Email { get; init; }
    public required string PhoneNumber { get; init; }
    public required string StreetAddress { get; init; }
    public required string City { get; init; }
    public string? Area { get; init; }
    public string? TrackingNumber { get; init; }
    public string? Carrier { get; init; }
    public bool IsGuestOrder { get; init; }
    public required IReadOnlyList<OrderLineDto> Items { get; init; }
    /// <summary>The steps the API accepts for this order right now.</summary>
    public IReadOnlyList<string> AllowedActions { get; init; } = [];
    public decimal RefundedAmount { get; init; }
    public decimal RefundableAmount { get; init; }
    /// <summary>False when a refund can only be recorded, for example cash on delivery.</summary>
    public bool CanSendRefund { get; init; }
    /// <summary>The goods left the store, so staff choose whether a full refund returns them to stock.</summary>
    public bool AskRestock { get; init; }
    /// <summary>Set while the payment provider neither confirms nor refuses the payment, so staff should check it.</summary>
    public DateTime? PaymentUnconfirmedSince { get; init; }
    public IReadOnlyList<OrderRefundDto> Refunds { get; init; } = [];
}

public sealed class OrderRefundDto
{
    public required int Id { get; init; }
    public required decimal Amount { get; init; }
    public required string Status { get; init; }
    public bool RecordedOnly { get; init; }
    public int? ReturnRequestId { get; init; }
    public string? GatewayRefundId { get; init; }
    public string? Reason { get; init; }
    public string? Note { get; init; }
    public string? CreatedByEmail { get; init; }
    public required DateTime CreatedAt { get; init; }
}

public sealed class DeliverOrderRequest
{
    /// <summary>For cash on delivery: false when the courier delivered without collecting the money.</summary>
    public bool CashCollected { get; init; } = true;
}

public sealed class ShipOrderRequest
{
    public required string Carrier { get; init; }
    public required string TrackingNumber { get; init; }
}

public sealed class AdminOrderActionResponse
{
    public required int OrderId { get; init; }
    public required string OrderStatus { get; init; }
    public required string PaymentStatus { get; init; }
    public required string Message { get; init; }
}

public sealed class ForceOrderActionRequest
{
    public string? Reason { get; init; }
}

public sealed class UpdateOrderLineRequest
{
    public required int OrderDetailId { get; init; }
    public required int Quantity { get; init; }
    public required decimal UnitPrice { get; init; }
}

public sealed class UpdateOrderDetailsRequest
{
    public required string Name { get; init; }
    public required string PhoneNumber { get; init; }
    public required string StreetAddress { get; init; }
    public required string City { get; init; }
    public string? Area { get; init; }
    public string? Carrier { get; init; }
    public string? TrackingNumber { get; init; }
}

public sealed class AdminOrderQuery
{
    /// <summary>
    /// An order status, or "ReadyToProcess" for the orders staff can start on. The main statuses also
    /// match the ones shown under the same tab: "Paid" includes Approved, "Shipped" includes OutForDelivery.
    /// </summary>
    public string? Status { get; init; }
    public string? PaymentStatus { get; init; }
    public string? PaymentMethod { get; init; }
    public DateTime? DateFrom { get; init; }
    public DateTime? DateTo { get; init; }
    public string? Search { get; init; }
    /// <summary>"id" or "orderTotal"; anything else lists the newest first.</summary>
    public string? Sort { get; init; }
    public string? Dir { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 50;
}

public sealed class AdminOrderListResponse
{
    public required IReadOnlyList<AdminOrderListItemDto> Items { get; init; }
    public required int TotalCount { get; init; }
    public required int Page { get; init; }
    public required int PageSize { get; init; }
}

public sealed class AdminOrderStatisticsDto
{
    public required int All { get; init; }
    /// <summary>Paid, company account and cash orders nobody started on yet.</summary>
    public required int ReadyToProcess { get; init; }
    public required int Pending { get; init; }
    public required int Approved { get; init; }
    public required int Processing { get; init; }
    public required int Shipped { get; init; }
    public required int Delivered { get; init; }
    public required int Cancelled { get; init; }
    /// <summary>Return requested or approved, returned, and refunded.</summary>
    public required int Returned { get; init; }
}

public sealed class AdminOrderAuditLogDto
{
    public required int Id { get; init; }
    public required int OrderHeaderId { get; init; }
    public required string Action { get; init; }
    public string? ActionDetails { get; init; }
    public string? PerformedByUserId { get; init; }
    public string? PerformedByUserEmail { get; init; }
    public string? OldOrderStatus { get; init; }
    public string? NewOrderStatus { get; init; }
    public string? OldPaymentStatus { get; init; }
    public string? NewPaymentStatus { get; init; }
    public required DateTime ActionDate { get; init; }
    public string? IpAddress { get; init; }
    public string? UserAgent { get; init; }
}
