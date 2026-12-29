using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Domain.Checkout;
using IdealWeightNutrition.Domain.Constants;
using IdealWeightNutrition.Domain.Returns;
using IdealWeightNutrition.Infrastructure.Persistence;
using IdealWeightNutrition.Utility;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace IdealWeightNutrition.Infrastructure.Services;

internal sealed record RefundCommand(decimal Amount)
{
    public string? Reason { get; init; }
    public bool RecordOnly { get; init; }
    public string? Reference { get; init; }
    public bool Restock { get; init; }
    public string? RequestKey { get; init; }
    public int? ReturnRequestId { get; init; }
}

/// <param name="Refundable">What is left to refund. Amounts still in progress count as spent.</param>
internal sealed record RefundSummary(IReadOnlyList<OrderRefund> Items, decimal Refunded, decimal Refundable, bool CanSend)
{
    public bool HasOpen => Items.Any(OrderRefundService.IsOpen);

    public OrderState StateOf(OrderHeader order) =>
        new(order.OrderStatus, order.PaymentStatus, order.PaymentMethod, HasOpen, Refundable);
}

internal interface IOrderRefundService
{
    Task<RefundSummary> GetSummaryAsync(OrderHeader order, CancellationToken cancellationToken);

    /// <summary>Returns the finished refund. Throws when it is not allowed, refused or unclear.</summary>
    Task<OrderRefund> RefundAsync(int orderId, RefundCommand command, CancellationToken cancellationToken);

    /// <summary>Staff checked the gateway and say whether an unclear refund was sent.</summary>
    Task<OrderRefund> ResolveAsync(int orderId, int refundId, bool wasSent, string? reference, CancellationToken cancellationToken);

    /// <summary>The server stopped while this refund was being sent, so its result is not known.</summary>
    bool IsStuck(OrderRefund refund);
}

/// <summary>
/// Gives money back. Each refund is saved before the gateway is called, under a lock on the order, so
/// the total can never pass what was paid and an unclear answer is never sent again by mistake.
/// </summary>
internal sealed class OrderRefundService : IOrderRefundService
{
    /// <summary>Longer than any gateway call can take.</summary>
    internal static readonly TimeSpan StuckAfter = TimeSpan.FromMinutes(5);

    private readonly AppDbContext _db;
    private readonly IDateTimeProvider _clock;
    private readonly IOrderGateway _gateway;
    private readonly OrderReversal _reversal;
    private readonly OrderAuditTrail _audit;
    private readonly ILogger<OrderRefundService> _logger;

    public OrderRefundService(
        AppDbContext db,
        IDateTimeProvider clock,
        IOrderGateway gateway,
        OrderReversal reversal,
        OrderAuditTrail audit,
        ILogger<OrderRefundService> logger)
    {
        _db = db;
        _clock = clock;
        _gateway = gateway;
        _reversal = reversal;
        _audit = audit;
        _logger = logger;
    }

    public static bool IsOpen(OrderRefund refund) =>
        refund.Status is OrderRefundStatuses.Processing or OrderRefundStatuses.NeedsCheck;

    public bool IsStuck(OrderRefund refund) =>
        refund.Status == OrderRefundStatuses.Processing && _clock.Now - refund.CreatedAt > StuckAfter;

    public async Task<RefundSummary> GetSummaryAsync(OrderHeader order, CancellationToken cancellationToken)
    {
        var refunds = await _db.OrderRefunds
            .AsNoTracking()
            .Where(r => r.OrderHeaderId == order.Id)
            .OrderByDescending(r => r.Id)
            .ToListAsync(cancellationToken);

        var refunded = refunds.Where(r => r.Status == OrderRefundStatuses.Succeeded).Sum(r => r.Amount);
        var reserved = refunds.Where(IsOpen).Sum(r => r.Amount);
        // Company orders on account are not paid yet, so there is no money to give back.
        var refundable = order.PaymentStatus is PaymentStatuses.Refunded or PaymentStatuses.DelayedPayment
            ? 0
            : Math.Max(0, Total(order) - refunded - reserved);
        return new RefundSummary(refunds, refunded, refundable, _gateway.CanRefund(order));
    }

    public async Task<OrderRefund> RefundAsync(int orderId, RefundCommand command, CancellationToken cancellationToken)
    {
        var amount = Prices.Round(command.Amount);
        var (order, refund, wholeOrder, isRepeat) = await ReserveAsync(orderId, amount, command, cancellationToken);
        if (isRepeat)
            return refund;

        // From here on the money may move, so nothing stops when the browser is closed.
        cancellationToken = CancellationToken.None;
        var result = refund.RecordedOnly
            ? new GatewayRefund(GatewayRefundOutcome.Sent, Clean(command.Reference, 200))
            : await _gateway.RefundAsync(order, refund, wholeOrder);

        switch (result.Outcome)
        {
            case GatewayRefundOutcome.Sent:
                return await FinishAsync(orderId, refund.Id, result.RefundId, cancellationToken);

            case GatewayRefundOutcome.Refused:
                await CloseAsync(refund, OrderRefundStatuses.Failed, result.Message, cancellationToken);
                throw new InvalidOperationException(result.Message ?? $"{order.PaymentMethod} refused the refund.");

            default:
                _logger.LogError("Refund #{RefundId} for order #{OrderId} has no clear result: {Message}", refund.Id, orderId, result.Message);
                await CloseAsync(refund, OrderRefundStatuses.NeedsCheck, result.Message, cancellationToken);
                throw new InvalidOperationException(
                    $"{order.PaymentMethod} did not confirm the refund, so it may or may not have been sent. Check it in the {order.PaymentMethod} portal, then confirm the result on the order page.");
        }
    }

    public async Task<OrderRefund> ResolveAsync(
        int orderId,
        int refundId,
        bool wasSent,
        string? reference,
        CancellationToken cancellationToken)
    {
        var refund = await _db.OrderRefunds.FirstOrDefaultAsync(r => r.Id == refundId && r.OrderHeaderId == orderId, cancellationToken)
            ?? throw new InvalidOperationException("Refund not found.");
        if (refund.Status != OrderRefundStatuses.NeedsCheck && !IsStuck(refund))
            throw new InvalidOperationException("This refund does not need checking.");

        if (wasSent)
            return await FinishAsync(orderId, refundId, Clean(reference, 200), cancellationToken);

        await CloseAsync(refund, OrderRefundStatuses.Failed, "Checked by staff: not sent.", cancellationToken);
        return refund;
    }

    /// <summary>Checks the rules and saves the refund as "Processing" before any money moves.</summary>
    private async Task<(OrderHeader Order, OrderRefund Refund, bool WholeOrder, bool IsRepeat)> ReserveAsync(
        int orderId,
        decimal amount,
        RefundCommand command,
        CancellationToken cancellationToken)
    {
        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        var order = await LockAsync(orderId, cancellationToken);
        var summary = await GetSummaryAsync(order, cancellationToken);
        var key = Clean(command.RequestKey, 64);

        if (key is not null
            && summary.Items.FirstOrDefault(r => r.RequestKey == key && r.Status == OrderRefundStatuses.Succeeded) is { } done)
        {
            return (order, done, false, true);
        }

        // Checked under the order's lock: a return cancelled a moment ago must not be refunded.
        if (command.ReturnRequestId is { } returnId
            && !await _db.ReturnRequests.AnyAsync(r => r.Id == returnId && r.Status == ReturnStatuses.Processing, cancellationToken))
        {
            throw new InvalidOperationException("Only processing return requests can be completed.");
        }

        if (OrderRules.BlockReason(OrderActions.Refund, StateForRefund(order, summary, command)) is { } reason)
            throw new InvalidOperationException(reason);
        if (amount <= 0)
            throw new InvalidOperationException("Refund amount must be greater than 0.");
        if (amount > summary.Refundable)
            throw new InvalidOperationException($"Only AED {summary.Refundable:F2} is left to refund on this order.");

        // Without a gateway payment (cash on delivery) there is nothing to send, only to record.
        var recordOnly = command.RecordOnly || order.PaymentMethod == PaymentMethods.Cod;
        if (recordOnly && order.PaymentMethod != PaymentMethods.Cod && string.IsNullOrWhiteSpace(command.Reference))
            throw new InvalidOperationException("Enter the reference of the refund you made.");
        if (!recordOnly && !summary.CanSend)
            throw new InvalidOperationException("This order has no online payment to refund. Give the money back another way and record it.");
        if (!recordOnly && order.PaymentStatus == PaymentStatuses.PartiallyRefunded && summary.Refunded == 0)
        {
            throw new InvalidOperationException(
                "An earlier refund on this order has no recorded amount. Check it in the gateway portal and record it first.");
        }

        var user = _audit.CurrentUser;
        var refund = new OrderRefund
        {
            OrderHeaderId = orderId,
            ReturnRequestId = command.ReturnRequestId,
            Amount = amount,
            RecordedOnly = recordOnly,
            Restock = command.Restock,
            Reason = Clean(command.Reason, 500),
            RequestKey = key,
            CreatedByUserId = user.Id,
            CreatedByEmail = user.Email,
            CreatedAt = _clock.Now
        };
        _db.OrderRefunds.Add(refund);
        await _db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return (order, refund, summary.Refunded == 0 && amount == Total(order), false);
    }

    /// <summary>
    /// Cash orders are often still "Pending" when their goods come back, although the courier
    /// collected the money. A return may record its refund then.
    /// </summary>
    private static OrderState StateForRefund(OrderHeader order, RefundSummary summary, RefundCommand command)
    {
        var state = summary.StateOf(order);
        return command.ReturnRequestId is not null
            && order.PaymentMethod == PaymentMethods.Cod
            && state.PaymentStatus is null or "" or PaymentStatuses.Pending
                ? state with { PaymentStatus = PaymentStatuses.Paid }
                : state;
    }

    /// <summary>The money is back with the customer: updates the order, and stock and promo once it is complete.</summary>
    private async Task<OrderRefund> FinishAsync(int orderId, int refundId, string? gatewayRefundId, CancellationToken cancellationToken)
    {
        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        var order = await LockAsync(orderId, cancellationToken);
        var refund = await _db.OrderRefunds.FirstAsync(r => r.Id == refundId, cancellationToken);
        await _db.Entry(refund).ReloadAsync(cancellationToken);
        if (!IsOpen(refund))
            return refund;

        refund.Status = OrderRefundStatuses.Succeeded;
        refund.GatewayRefundId = gatewayRefundId;
        refund.CompletedAt = _clock.Now;
        await _db.SaveChangesAsync(cancellationToken);

        var oldOrderStatus = order.OrderStatus;
        var oldPaymentStatus = order.PaymentStatus;
        var refunded = (await GetSummaryAsync(order, cancellationToken)).Refunded;
        var isComplete = refunded >= Total(order);

        order.PaymentStatus = isComplete ? PaymentStatuses.Refunded : PaymentStatuses.PartiallyRefunded;
        if (isComplete && refund.ReturnRequestId is null)
            order.OrderStatus = OrderStatuses.Refunded;
        await _db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        await _audit.LogAsync(
            orderId,
            refund.RecordedOnly ? "Record Refund" : "Refund Order",
            actionDetails: $"Amount: AED {refund.Amount:F2}" + (refund.Reason is null ? "" : $", Reason: {refund.Reason}"),
            oldOrderStatus: oldOrderStatus,
            newOrderStatus: order.OrderStatus,
            oldPaymentStatus: oldPaymentStatus,
            newPaymentStatus: order.PaymentStatus,
            cancellationToken: cancellationToken);

        if (isComplete)
            await GiveBackAsync(order, refund, oldOrderStatus, cancellationToken);

        return refund;
    }

    /// <summary>A return brings its own goods back when it is completed, so those are left to it.</summary>
    private async Task GiveBackAsync(OrderHeader order, OrderRefund refund, string? oldOrderStatus, CancellationToken cancellationToken)
    {
        // Given back when the order was cancelled.
        if (oldOrderStatus == OrderStatuses.Cancelled)
            return;

        if (OrderRules.IsBeforeShipping(oldOrderStatus))
        {
            await _reversal.RestoreStockAsync(order, cancellationToken);
            await _reversal.ReleasePromoUsageAsync(order, cancellationToken);
            return;
        }

        if (!refund.Restock || refund.ReturnRequestId is not null)
            return;

        var hasOpenReturn = await _db.ReturnRequests.AnyAsync(
            r => r.OrderHeaderId == order.Id
                && (r.Status == ReturnStatuses.Pending
                    || r.Status == ReturnStatuses.Approved
                    || r.Status == ReturnStatuses.Processing),
            cancellationToken);
        if (!hasOpenReturn)
            await _reversal.RestoreStockAsync(order, cancellationToken);
    }

    private async Task CloseAsync(OrderRefund refund, string status, string? note, CancellationToken cancellationToken)
    {
        refund.Status = status;
        refund.Note = Clean(note, 500);
        refund.CompletedAt = status == OrderRefundStatuses.Failed ? _clock.Now : null;
        await _db.SaveChangesAsync(cancellationToken);
        await _audit.LogAsync(
            refund.OrderHeaderId,
            status == OrderRefundStatuses.Failed ? "Refund Not Sent" : "Refund Needs Checking",
            actionDetails: $"Amount: AED {refund.Amount:F2}. {refund.Note}",
            cancellationToken: cancellationToken);
    }

    private async Task<OrderHeader> LockAsync(int orderId, CancellationToken cancellationToken)
    {
        await _db.LockOrderAsync(orderId, cancellationToken);
        var order = await _db.OrderHeaders.FirstOrDefaultAsync(o => o.Id == orderId, cancellationToken)
            ?? throw new InvalidOperationException("Order not found.");
        await _db.Entry(order).ReloadAsync(cancellationToken);
        return order;
    }

    private static decimal Total(OrderHeader order) =>
        Prices.Round(order.OrderTotal);

    private static string? Clean(string? value, int maxLength) =>
        string.IsNullOrWhiteSpace(value) ? null : OrderAuditTrail.Truncate(value.Trim(), maxLength);
}

internal static class OrderLock
{
    /// <summary>
    /// Makes other refunds and edits of this order wait until the current transaction ends.
    /// The update changes nothing; it only takes the row's lock.
    /// </summary>
    public static Task LockOrderAsync(this AppDbContext db, int orderId, CancellationToken cancellationToken) =>
        db.OrderHeaders
            .Where(o => o.Id == orderId)
            .ExecuteUpdateAsync(s => s.SetProperty(o => o.OrderStatus, o => o.OrderStatus), cancellationToken);
}
