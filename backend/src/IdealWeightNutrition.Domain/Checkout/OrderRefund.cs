namespace IdealWeightNutrition.Domain.Checkout;

/// <summary>One attempt to give money back for an order.</summary>
public sealed class OrderRefund
{
    public int Id { get; set; }
    public int OrderHeaderId { get; set; }
    public int? ReturnRequestId { get; set; }
    public decimal Amount { get; set; }
    public string Status { get; set; } = OrderRefundStatuses.Processing;
    /// <summary>The money was given back outside this system (cash, gateway portal); nothing was sent.</summary>
    public bool RecordedOnly { get; set; }
    /// <summary>Staff asked to put shipped goods back in stock once the order is fully refunded.</summary>
    public bool Restock { get; set; }
    public string? GatewayRefundId { get; set; }
    public string? Reason { get; set; }
    public string? Note { get; set; }
    /// <summary>Identifies one click, so sending it twice makes one refund.</summary>
    public string? RequestKey { get; set; }
    public string? CreatedByUserId { get; set; }
    public string? CreatedByEmail { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
}

public static class OrderRefundStatuses
{
    public const string Processing = "Processing";
    /// <summary>The gateway gave no clear answer. The amount stays reserved until staff check it.</summary>
    public const string NeedsCheck = "NeedsCheck";
    public const string Succeeded = "Succeeded";
    public const string Failed = "Failed";
}
