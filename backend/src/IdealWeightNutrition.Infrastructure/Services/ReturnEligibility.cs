using IdealWeightNutrition.Domain.Constants;

namespace IdealWeightNutrition.Infrastructure.Services;

/// <summary>
/// Single source of truth for "can this order be returned?". Used when creating a return and when
/// building order responses, so the storefront only offers "Request return" when the API will accept it.
/// </summary>
internal static class ReturnEligibility
{
    public const int WindowDaysDelivered = 14;
    public const int WindowDaysShipped = 30;

    public static DateTime? Deadline(string? orderStatus, DateTime shippingDate) => orderStatus switch
    {
        OrderStatuses.Delivered => shippingDate.AddDays(WindowDaysDelivered),
        OrderStatuses.Shipped or OrderStatuses.OutForDelivery => shippingDate.AddDays(WindowDaysShipped),
        _ => null
    };

    /// <summary>Null when a return can be requested; otherwise the reason it can't.</summary>
    public static string? BlockReason(string? orderStatus, DateTime shippingDate, DateTime now, bool hasActiveReturn)
    {
        var deadline = Deadline(orderStatus, shippingDate);
        if (deadline is null)
            return "Only shipped or delivered orders can be returned.";
        if (now > deadline)
            return "The return window for this order has passed.";
        if (hasActiveReturn)
            return "A return request already exists for this order.";
        return null;
    }
}
