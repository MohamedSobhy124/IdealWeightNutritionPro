using IdealWeightNutrition.Domain.Constants;
using IdealWeightNutrition.Infrastructure.Services;

namespace IdealWeightNutrition.Application.Tests.Orders;

public sealed class ReturnEligibilityTests
{
    private static readonly DateTime Shipped = new(2026, 1, 4);

    [Fact]
    public void Delivered_order_past_14_days_is_blocked()
    {
        // Order #115 case: delivered 4 Jan, return attempted in November.
        var reason = ReturnEligibility.BlockReason(OrderStatuses.Delivered, Shipped, null, new DateTime(2026, 11, 24), false);

        Assert.Equal("The return window for this order has passed.", reason);
    }

    [Fact]
    public void Delivered_order_within_14_days_is_allowed()
    {
        Assert.Null(ReturnEligibility.BlockReason(OrderStatuses.Delivered, Shipped, null, Shipped.AddDays(14), false));
    }

    [Fact]
    public void The_14_days_start_at_delivery_not_at_shipping()
    {
        var delivered = Shipped.AddDays(10);

        Assert.Equal(delivered.AddDays(14), ReturnEligibility.Deadline(OrderStatuses.Delivered, Shipped, delivered));
        Assert.Null(ReturnEligibility.BlockReason(OrderStatuses.Delivered, Shipped, delivered, delivered.AddDays(14), false));
        Assert.NotNull(ReturnEligibility.BlockReason(OrderStatuses.Delivered, Shipped, delivered, delivered.AddDays(15), false));
    }

    [Fact]
    public void Shipped_order_has_30_day_window()
    {
        Assert.Null(ReturnEligibility.BlockReason(OrderStatuses.Shipped, Shipped, null, Shipped.AddDays(30), false));
        Assert.NotNull(ReturnEligibility.BlockReason(OrderStatuses.Shipped, Shipped, null, Shipped.AddDays(31), false));
    }

    [Fact]
    public void Open_return_blocks_another()
    {
        Assert.NotNull(ReturnEligibility.BlockReason(OrderStatuses.Delivered, Shipped, null, Shipped.AddDays(1), true));
    }

    [Fact]
    public void Unshipped_order_is_blocked()
    {
        Assert.Null(ReturnEligibility.Deadline(OrderStatuses.Processing, Shipped, null));
        Assert.NotNull(ReturnEligibility.BlockReason(OrderStatuses.Processing, Shipped, null, Shipped, false));
    }
}
