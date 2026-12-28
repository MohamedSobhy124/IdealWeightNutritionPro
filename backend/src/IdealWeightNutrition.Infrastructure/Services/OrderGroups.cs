using System.Linq.Expressions;
using IdealWeightNutrition.Domain.Checkout;
using IdealWeightNutrition.Domain.Constants;
using IdealWeightNutrition.Infrastructure.Persistence;

namespace IdealWeightNutrition.Infrastructure.Services;

/// <summary>
/// How staff screens group orders. The tab counts, the rows behind a tab, the dashboard and the menu
/// badge all use these groups, so a number always matches the list it opens.
/// </summary>
internal static class OrderGroups
{
    /// <summary>Filter value for <see cref="ReadyToProcess"/>: a rule over several fields, not a status.</summary>
    public const string ReadyFilter = "ReadyToProcess";

    public static readonly string[] Pending = [OrderStatuses.Pending];
    public static readonly string[] Paid = [OrderStatuses.Paid, OrderStatuses.Approved];
    public static readonly string[] Processing = [OrderStatuses.Processing, OrderStatuses.PreparingShipping];
    public static readonly string[] Shipped = [OrderStatuses.Shipped, OrderStatuses.OutForDelivery];
    public static readonly string[] Delivered = [OrderStatuses.Delivered];
    public static readonly string[] Cancelled = [OrderStatuses.Cancelled];

    public static readonly string[] Returned =
    [
        OrderStatuses.Returned, OrderStatuses.ReturnRequested, OrderStatuses.ReturnApproved,
        OrderStatuses.Refunded, OrderStatuses.PartiallyRefunded
    ];

    private static readonly string[][] All = [Pending, Paid, Processing, Shipped, Delivered, Cancelled, Returned];

    /// <summary>Not started yet: the steps before Processing.</summary>
    private static readonly string[] NotStarted =
        [OrderStatuses.Pending, OrderStatuses.Approved, OrderStatuses.Paid, OrderStatuses.PartiallyRefunded];

    private static readonly string[] Online = [PaymentMethods.Geidea, PaymentMethods.Tamara, PaymentMethods.Tabby];
    private static readonly string[] Settled = [PaymentStatuses.Paid, PaymentStatuses.DelayedPayment, PaymentStatuses.Authorized];
    private static readonly string[] OpenRefund = [OrderRefundStatuses.Processing, OrderRefundStatuses.NeedsCheck];

    /// <summary>
    /// Orders that match a status filter. The first status of a group stands for the whole group, as
    /// does "Approved"; any other status matches only itself. Orders without a status count as Pending.
    /// </summary>
    public static Expression<Func<OrderHeader, bool>> HasStatus(string status)
    {
        var statuses = status == OrderStatuses.Approved
            ? Paid
            : All.FirstOrDefault(group => group[0] == status) ?? [status];
        return statuses.Contains(OrderStatuses.Pending)
            ? o => o.OrderStatus == null || o.OrderStatus == "" || statuses.Contains(o.OrderStatus)
            : o => o.OrderStatus != null && statuses.Contains(o.OrderStatus);
    }

    /// <summary>
    /// Orders staff can start working on now: paid, on a company account, or cash on delivery. The same
    /// rule as "start processing" in <see cref="OrderRules"/>, written for SQL; a test compares the two.
    /// </summary>
    public static IQueryable<OrderHeader> ReadyToProcess(this AppDbContext db) =>
        db.OrderHeaders.Where(o =>
            (o.OrderStatus == null || o.OrderStatus == "" || NotStarted.Contains(o.OrderStatus))
            && ((o.PaymentStatus != null && Settled.Contains(o.PaymentStatus))
                || (o.PaymentStatus == PaymentStatuses.PartiallyRefunded
                    && Math.Round(o.OrderTotal, 2) > (db.OrderRefunds
                        .Where(r => r.OrderHeaderId == o.Id && r.Status == OrderRefundStatuses.Succeeded)
                        .Sum(r => (decimal?)r.Amount) ?? 0))
                || ((o.PaymentStatus == null || o.PaymentStatus == "" || o.PaymentStatus == PaymentStatuses.Pending)
                    && (o.PaymentMethod == null || !Online.Contains(o.PaymentMethod))))
            && !db.OrderRefunds.Any(r => r.OrderHeaderId == o.Id && OpenRefund.Contains(r.Status)));
}
