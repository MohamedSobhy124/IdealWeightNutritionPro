using IdealWeightNutrition.Domain.Constants;

namespace IdealWeightNutrition.Infrastructure.Services;

/// <summary>What staff can do to an order. The admin screen receives these names in <c>allowedActions</c>.</summary>
internal static class OrderActions
{
    public const string StartProcessing = "startProcessing";
    public const string Ship = "ship";
    public const string Deliver = "deliver";
    public const string Cancel = "cancel";
    public const string ForceComplete = "forceComplete";
    public const string ForceCancel = "forceCancel";
    public const string EditItems = "editItems";
    public const string Refund = "refund";
    public const string CollectCash = "collectCash";
}

/// <param name="HasOpenRefund">A refund is being sent, or waits for staff to check it.</param>
internal sealed record OrderState(
    string? OrderStatus,
    string? PaymentStatus,
    string? PaymentMethod,
    bool HasOpenRefund = false,
    decimal Refundable = 0);

/// <summary>
/// Single source of truth for "is this step allowed?". The API enforces it and the admin screen
/// shows only the steps it returns, so the two cannot disagree.
/// </summary>
internal static class OrderRules
{
    private static readonly string[] BeforeShipping =
    [
        OrderStatuses.Pending, OrderStatuses.Approved, OrderStatuses.Paid, OrderStatuses.Processing,
        OrderStatuses.PreparingShipping, OrderStatuses.PartiallyRefunded
    ];

    private static readonly string[] OnTheWay = [OrderStatuses.Shipped, OrderStatuses.OutForDelivery];

    /// <summary>The order statuses each step can start from.</summary>
    private static readonly Dictionary<string, string[]> AllowedFrom = new()
    {
        [OrderActions.StartProcessing] = BeforeShipping.Except([OrderStatuses.Processing]).ToArray(),
        [OrderActions.Ship] = BeforeShipping,
        [OrderActions.Deliver] = OnTheWay,
        [OrderActions.Cancel] = BeforeShipping,
        [OrderActions.EditItems] = BeforeShipping,
        [OrderActions.ForceComplete] = [.. BeforeShipping, .. OnTheWay],
        [OrderActions.ForceCancel] =
        [
            .. BeforeShipping, .. OnTheWay, OrderStatuses.Delivered,
            OrderStatuses.ReturnRequested, OrderStatuses.ReturnApproved
        ],
        [OrderActions.Refund] =
        [
            .. BeforeShipping, .. OnTheWay, OrderStatuses.Delivered,
            OrderStatuses.ReturnRequested, OrderStatuses.ReturnApproved, OrderStatuses.Returned,
            // Only when it is paid, see below: the customer paid after staff had cancelled it.
            OrderStatuses.Cancelled
        ],
        [OrderActions.CollectCash] =
        [
            .. OnTheWay, OrderStatuses.Delivered, OrderStatuses.ReturnRequested, OrderStatuses.ReturnApproved
        ]
    };

    /// <summary>Steps that give money away or skip a check. The API refuses them for employees as well.</summary>
    private static readonly string[] AdminOnly =
        [OrderActions.Refund, OrderActions.ForceCancel, OrderActions.ForceComplete];

    public static IReadOnlyList<string> Allowed(OrderState state, bool isAdmin) =>
        AllowedFrom.Keys
            .Where(action => (isAdmin || !AdminOnly.Contains(action)) && BlockReason(action, state) is null)
            .ToList();

    /// <summary>Null when the step is allowed; otherwise the reason to show.</summary>
    public static string? BlockReason(string action, OrderState state)
    {
        if (state.HasOpenRefund)
            return "A refund for this order is in progress or needs checking. Finish it first.";

        var status = string.IsNullOrEmpty(state.OrderStatus) ? OrderStatuses.Pending : state.OrderStatus;
        if (!AllowedFrom[action].Contains(status))
            return $"This is not possible while the order is \"{status}\".";

        return action switch
        {
            OrderActions.StartProcessing or OrderActions.Ship when !CanFulfil(state) =>
                "This order is not paid, or its payment was refunded or cancelled.",
            OrderActions.Cancel when state.PaymentStatus is PaymentStatuses.PartiallyRefunded or PaymentStatuses.Refunded =>
                "Part of this order was already refunded. Refund the rest instead of cancelling.",
            OrderActions.ForceCancel when HoldsMoney(state.PaymentStatus) =>
                "The customer has paid for this order. Refund it instead, so the money goes back.",
            OrderActions.ForceComplete when state.PaymentStatus is PaymentStatuses.Refunded or PaymentStatuses.Cancelled =>
                "The payment for this order was refunded or cancelled.",
            OrderActions.EditItems when !CanEditItems(state) =>
                "Items can only be changed on orders that are not paid online or already paid.",
            OrderActions.Refund when state.PaymentStatus is not (PaymentStatuses.Paid or PaymentStatuses.PartiallyRefunded) =>
                "Only paid orders can be refunded.",
            OrderActions.CollectCash when !AwaitsCash(state.PaymentMethod, state.PaymentStatus) =>
                "This order has no cash left to collect.",
            OrderActions.Refund when state.Refundable <= 0 =>
                "This order is already fully refunded.",
            _ => null
        };
    }

    public static bool IsBeforeShipping(string? orderStatus) =>
        string.IsNullOrEmpty(orderStatus) || BeforeShipping.Contains(orderStatus);

    public static bool IsOnlineMethod(string? method) =>
        method is PaymentMethods.Geidea or PaymentMethods.Tamara or PaymentMethods.Tabby;

    /// <summary>Cash on delivery that is not collected yet. Company orders on account are paid another way.</summary>
    public static bool AwaitsCash(string? method, string? paymentStatus) =>
        method == PaymentMethods.Cod && paymentStatus is null or "" or PaymentStatuses.Pending;

    /// <summary>True when the customer's payment is arranged (paid, authorised, or on account).</summary>
    public static bool IsPaymentSettled(string? paymentStatus) =>
        paymentStatus is PaymentStatuses.Paid or PaymentStatuses.DelayedPayment
            or PaymentStatuses.Authorized or PaymentStatuses.PartiallyRefunded;

    /// <summary>
    /// Whether an order's goods are out of the stock count. Orders record it themselves; older ones
    /// took stock at checkout for cash and once payment was confirmed for online payment.
    /// </summary>
    public static bool HoldsStock(bool? stockTaken, string? paymentMethod, string? paymentStatus) =>
        stockTaken ?? (paymentMethod == PaymentMethods.Cod || IsPaymentSettled(paymentStatus));

    /// <summary>The customer's own money is with us or the gateway (not a company order on account).</summary>
    private static bool HoldsMoney(string? paymentStatus) =>
        paymentStatus is PaymentStatuses.Paid or PaymentStatuses.Authorized or PaymentStatuses.PartiallyRefunded;

    private static bool CanFulfil(OrderState state) =>
        (IsPaymentSettled(state.PaymentStatus)
            // Orders from before refunds were added up can be "partially" refunded in full.
            && (state.PaymentStatus != PaymentStatuses.PartiallyRefunded || state.Refundable > 0))
        || (!IsOnlineMethod(state.PaymentMethod)
            && state.PaymentStatus is null or "" or PaymentStatuses.Pending);

    /// <summary>
    /// An online order's amount is fixed at the gateway from checkout on: a changed total would make
    /// the shop reject the customer's payment.
    /// </summary>
    private static bool CanEditItems(OrderState state) =>
        !IsOnlineMethod(state.PaymentMethod)
        && state.PaymentStatus is null or "" or PaymentStatuses.Pending or PaymentStatuses.DelayedPayment;
}
