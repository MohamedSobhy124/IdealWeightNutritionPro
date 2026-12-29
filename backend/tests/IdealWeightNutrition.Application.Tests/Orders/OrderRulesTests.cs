using IdealWeightNutrition.Domain.Constants;
using IdealWeightNutrition.Infrastructure.Services;

namespace IdealWeightNutrition.Application.Tests.Orders;

public sealed class OrderRulesTests
{
    [Theory]
    // Refunded, cancelled and unpaid online orders never go out of the door (PAY-10).
    [InlineData(OrderStatuses.Refunded, PaymentStatuses.Refunded, PaymentMethods.Geidea, "")]
    [InlineData(OrderStatuses.Cancelled, PaymentStatuses.Cancelled, PaymentMethods.Geidea, "")]
    [InlineData(OrderStatuses.Cancelled, PaymentStatuses.Rejected, PaymentMethods.Geidea, "")]
    [InlineData(OrderStatuses.Cancelled, PaymentStatuses.Refunded, PaymentMethods.Geidea, "")]
    // Paid after staff had cancelled it: the money goes back, and nothing else is possible (PAY-32).
    [InlineData(OrderStatuses.Cancelled, PaymentStatuses.Paid, PaymentMethods.Geidea, "refund")]
    [InlineData(OrderStatuses.Cancelled, PaymentStatuses.PartiallyRefunded, PaymentMethods.Tabby, "refund")]
    [InlineData(OrderStatuses.Processing, PaymentStatuses.Refunded, PaymentMethods.Geidea, "forceCancel")]
    [InlineData(OrderStatuses.Pending, PaymentStatuses.Pending, PaymentMethods.Geidea, "cancel,forceComplete,forceCancel")]
    // A paid order can be refunded, not force-cancelled (PAY-03) or edited (PAY-18).
    [InlineData(OrderStatuses.Paid, PaymentStatuses.Paid, PaymentMethods.Geidea, "startProcessing,ship,cancel,forceComplete,refund")]
    [InlineData(OrderStatuses.Processing, PaymentStatuses.Paid, PaymentMethods.Tabby, "ship,cancel,forceComplete,refund")]
    [InlineData(OrderStatuses.Processing, PaymentStatuses.PartiallyRefunded, PaymentMethods.Tabby, "ship,forceComplete,refund")]
    [InlineData(OrderStatuses.Shipped, PaymentStatuses.Paid, PaymentMethods.Tamara, "deliver,forceComplete,refund")]
    [InlineData(OrderStatuses.Delivered, PaymentStatuses.Paid, PaymentMethods.Tamara, "refund")]
    [InlineData(OrderStatuses.Returned, PaymentStatuses.PartiallyRefunded, PaymentMethods.Geidea, "refund")]
    // Cash orders and company orders on account are fulfilled before they are paid.
    [InlineData(OrderStatuses.Pending, PaymentStatuses.Pending, PaymentMethods.Cod, "startProcessing,ship,cancel,editItems,forceComplete,forceCancel")]
    [InlineData(OrderStatuses.Shipped, PaymentStatuses.Pending, PaymentMethods.Cod, "deliver,forceComplete,forceCancel,collectCash")]
    [InlineData(OrderStatuses.Delivered, PaymentStatuses.Pending, PaymentMethods.Cod, "forceCancel,collectCash")]
    [InlineData(OrderStatuses.Delivered, PaymentStatuses.Paid, PaymentMethods.Cod, "refund")]
    [InlineData(OrderStatuses.Delivered, PaymentStatuses.DelayedPayment, PaymentMethods.Cod, "forceCancel")]
    [InlineData(OrderStatuses.Delivered, PaymentStatuses.Pending, PaymentMethods.Tabby, "forceCancel")]
    [InlineData(OrderStatuses.Paid, PaymentStatuses.DelayedPayment, PaymentMethods.Cod, "startProcessing,ship,cancel,editItems,forceComplete,forceCancel")]
    public void Each_order_state_allows_only_its_own_steps(string order, string payment, string method, string expected) =>
        Assert.Equal(
            expected.Split(',', StringSplitOptions.RemoveEmptyEntries).Order(),
            OrderRules.Allowed(new OrderState(order, payment, method, Refundable: 100), isAdmin: true).Order());

    [Fact]
    public void An_order_with_nothing_left_after_partial_refunds_is_not_shipped() =>
        Assert.DoesNotContain(OrderActions.Ship, OrderRules.Allowed(
            new OrderState(OrderStatuses.Paid, PaymentStatuses.PartiallyRefunded, PaymentMethods.Geidea, Refundable: 0), isAdmin: true));

    [Fact]
    public void Nothing_is_allowed_while_a_refund_is_open() =>
        Assert.Empty(OrderRules.Allowed(
            new OrderState(OrderStatuses.Paid, PaymentStatuses.Paid, PaymentMethods.Geidea, HasOpenRefund: true, Refundable: 100), isAdmin: true));

    [Theory]
    [InlineData(OrderStatuses.Paid, PaymentStatuses.Paid, PaymentMethods.Geidea)]
    [InlineData(OrderStatuses.Pending, PaymentStatuses.Pending, PaymentMethods.Cod)]
    [InlineData(OrderStatuses.Delivered, PaymentStatuses.Paid, PaymentMethods.Cod)]
    public void Employees_are_not_offered_refunds_or_forced_steps(string order, string payment, string method)
    {
        var state = new OrderState(order, payment, method, Refundable: 100);
        Assert.Equal(
            OrderRules.Allowed(state, isAdmin: true).Except([OrderActions.Refund, OrderActions.ForceCancel, OrderActions.ForceComplete]),
            OrderRules.Allowed(state, isAdmin: false));
    }
}
