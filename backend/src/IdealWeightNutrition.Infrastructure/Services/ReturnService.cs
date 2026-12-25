using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Contracts.Returns;
using IdealWeightNutrition.Domain.Catalogue;
using IdealWeightNutrition.Domain.Checkout;
using IdealWeightNutrition.Domain.Constants;
using IdealWeightNutrition.Domain.Returns;
using IdealWeightNutrition.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace IdealWeightNutrition.Infrastructure.Services;

internal sealed class ReturnService : IReturnService
{
    private readonly AppDbContext _db;
    private readonly IDateTimeProvider _clock;
    private readonly IInventoryService _inventory;
    private readonly IEmailService _email;
    private readonly IAdminNotificationService _adminNotifications;
    private readonly IOrderAccessTokenService _accessTokens;
    private readonly IOrderRefundService _refunds;
    private readonly OrderAuditTrail _audit;
    private readonly ILogger<ReturnService> _logger;

    public ReturnService(
        AppDbContext db,
        IDateTimeProvider clock,
        IInventoryService inventory,
        IEmailService email,
        IAdminNotificationService adminNotifications,
        IOrderAccessTokenService accessTokens,
        IOrderRefundService refunds,
        OrderAuditTrail audit,
        ILogger<ReturnService> logger)
    {
        _refunds = refunds;
        _audit = audit;
        _logger = logger;
        _accessTokens = accessTokens;
        _db = db;
        _clock = clock;
        _inventory = inventory;
        _email = email;
        _adminNotifications = adminNotifications;
    }

    public async Task<ReturnRequestDto> CreateReturnAsync(
        CreateReturnRequest request,
        string? userId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.Reason))
            throw new InvalidOperationException("Return reason is required.");
        if (request.Items.Count == 0)
            throw new InvalidOperationException("At least one item must be selected for return.");

        var order = await ResolveOrderForReturnAsync(request.OrderId, userId, request.AccessToken, cancellationToken);

        // One request at a time per order, so two sent together cannot both open a return.
        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        await _db.LockOrderAsync(order.Id, cancellationToken);
        await _db.Entry(order).ReloadAsync(cancellationToken);
        await EnsureReturnEligibleAsync(order, cancellationToken);

        var items = request.Items.Where(i => i.Quantity > 0).ToList();
        if (items.Count == 0)
            throw new InvalidOperationException("At least one item must be selected for return.");
        await EnsureQuantitiesAsync(order.Id, items, cancellationToken);

        var orderDetails = await _db.OrderDetails
            .Where(d => d.OrderHeaderId == order.Id)
            .ToListAsync(cancellationToken);
        var returnItems = items.Select(item => new ReturnRequestItem
        {
            OrderDetailId = item.OrderDetailId,
            Quantity = item.Quantity,
            ReturnPrice = (decimal)orderDetails.First(d => d.Id == item.OrderDetailId).Price,
            ItemReason = item.ItemReason,
            ItemCondition = item.ItemCondition ?? "New"
        }).ToList();

        var isGuest = order.IsGuestOrder;
        var returnRequest = new ReturnRequest
        {
            OrderHeaderId = order.Id,
            ApplicationUserId = isGuest ? null : userId,
            Email = order.Email?.Trim(),
            PhoneNumber = isGuest ? order.PhoneNumber : null,
            Reason = request.Reason.Trim(),
            AdditionalNotes = request.AdditionalNotes?.Trim(),
            Status = ReturnStatuses.Pending,
            RequestDate = _clock.Now,
            RefundAmount = AmountPaid(order, orderDetails, returnItems),
            RefundStatus = RefundStatuses.Pending,
            Items = returnItems
        };

        _db.ReturnRequests.Add(returnRequest);
        await SetOrderStatusAsync(order, OrderStatuses.ReturnRequested, "Return Requested", cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        await TryNotifyCustomerAsync(returnRequest.Id, cancellationToken);
        await _adminNotifications.NotifyNewReturnRequestAsync(returnRequest.Id, cancellationToken);

        return await MapReturnAsync(returnRequest.Id, cancellationToken);
    }

    public async Task<IReadOnlyList<ReturnListItemDto>> ListUserReturnsAsync(
        string userId,
        CancellationToken cancellationToken = default) =>
        await _db.ReturnRequests
            .AsNoTracking()
            .Where(r => r.ApplicationUserId == userId)
            .OrderByDescending(r => r.RequestDate)
            .Select(r => new ReturnListItemDto
            {
                Id = r.Id,
                OrderId = r.OrderHeaderId,
                Status = r.Status,
                RequestDate = r.RequestDate,
                CustomerEmail = r.Email,
                RefundAmount = r.RefundAmount
            })
            .ToListAsync(cancellationToken);

    public async Task<ReturnRequestDto?> GetReturnAsync(
        int returnId,
        string? userId,
        string? accessToken,
        CancellationToken cancellationToken = default)
    {
        var access = await _db.ReturnRequests
            .AsNoTracking()
            .Where(r => r.Id == returnId)
            .Join(
                _db.OrderHeaders,
                r => r.OrderHeaderId,
                o => o.Id,
                (r, o) => new { r.ApplicationUserId, OrderId = o.Id, OrderUserId = o.ApplicationUserId, o.Email })
            .FirstOrDefaultAsync(cancellationToken);

        if (access is null)
            return null;

        var isOwner = !string.IsNullOrEmpty(userId) && access.ApplicationUserId == userId;
        if (!isOwner && !_accessTokens.IsValid(access.OrderId, access.OrderUserId, access.Email, accessToken))
            return null;

        return await MapReturnAsync(returnId, cancellationToken);
    }

    public async Task<IReadOnlyList<ReturnListItemDto>> ListAdminReturnsAsync(
        string? status,
        CancellationToken cancellationToken = default)
    {
        var query = _db.ReturnRequests.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(status) && !status.Equals("all", StringComparison.OrdinalIgnoreCase))
            query = query.Where(r => r.Status == status);

        return await query
            .OrderByDescending(r => r.RequestDate)
            .Join(
                _db.OrderHeaders.AsNoTracking(),
                r => r.OrderHeaderId,
                o => o.Id,
                (r, o) => new ReturnListItemDto
                {
                    Id = r.Id,
                    OrderId = r.OrderHeaderId,
                    Status = r.Status,
                    RequestDate = r.RequestDate,
                    CustomerEmail = r.Email ?? o.Email,
                    RefundAmount = r.RefundAmount
                })
            .ToListAsync(cancellationToken);
    }

    public async Task<ReturnRequestDto?> GetAdminReturnAsync(int returnId, CancellationToken cancellationToken = default)
    {
        if (!await _db.ReturnRequests.AsNoTracking().AnyAsync(r => r.Id == returnId, cancellationToken))
            return null;

        var order = await _db.ReturnRequests.AsNoTracking()
            .Where(r => r.Id == returnId)
            .Select(r => r.OrderHeader!)
            .FirstAsync(cancellationToken);
        return await MapReturnAsync(returnId, cancellationToken, await _refunds.GetSummaryAsync(order, cancellationToken));
    }

    public async Task<ReturnActionResponse> ApproveReturnAsync(
        int returnId,
        ApproveReturnRequest request,
        CancellationToken cancellationToken = default)
    {
        var returnRequest = await ChangeAsync(returnId, async (returnRequest, order) =>
        {
            if (returnRequest.Status != ReturnStatuses.Pending)
                throw new InvalidOperationException("Only pending return requests can be approved.");

            returnRequest.Status = ReturnStatuses.Approved;
            returnRequest.ApprovedDate = _clock.Now;
            returnRequest.AdminNotes = request.AdminNotes?.Trim();

            if (!string.IsNullOrWhiteSpace(request.ReturnTrackingNumber))
            {
                returnRequest.ReturnTrackingNumber = request.ReturnTrackingNumber.Trim();
                returnRequest.ReturnCarrier = request.ReturnCarrier?.Trim();
                returnRequest.ReturnShippedDate = _clock.Now;
            }

            await SetOrderStatusAsync(order, OrderStatuses.ReturnApproved, "Return Approved", cancellationToken);
        }, cancellationToken);

        return Response(returnRequest, "Return request approved.");
    }

    public async Task<ReturnActionResponse> RejectReturnAsync(
        int returnId,
        RejectReturnRequest request,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.RejectionReason))
            throw new InvalidOperationException("Rejection reason is required.");

        var returnRequest = await ChangeAsync(returnId, async (returnRequest, order) =>
        {
            if (returnRequest.Status != ReturnStatuses.Pending)
                throw new InvalidOperationException("Only pending return requests can be rejected.");

            returnRequest.Status = ReturnStatuses.Rejected;
            returnRequest.RejectedDate = _clock.Now;
            returnRequest.RejectionReason = request.RejectionReason.Trim();
            returnRequest.AdminNotes = request.AdminNotes?.Trim();
            await RestoreOrderStatusAsync(order, "Return Rejected", cancellationToken);
        }, cancellationToken);

        return Response(returnRequest, "Return request rejected.");
    }

    public async Task<ReturnActionResponse> MarkReturnReceivedAsync(
        int returnId,
        CancellationToken cancellationToken = default)
    {
        var returnRequest = await ChangeAsync(returnId, (returnRequest, _) =>
        {
            if (returnRequest.Status is not ReturnStatuses.Approved and not ReturnStatuses.Processing)
                throw new InvalidOperationException("Only approved return requests can be marked as received.");

            returnRequest.Status = ReturnStatuses.Processing;
            returnRequest.ReturnReceivedDate = _clock.Now;
            return Task.CompletedTask;
        }, cancellationToken);

        return Response(returnRequest, "Return marked as received.");
    }

    public async Task<ReturnActionResponse> CompleteReturnAsync(
        int returnId,
        CompleteReturnRequest request,
        CancellationToken cancellationToken = default)
    {
        var returnRequest = await RequireReturnAsync(returnId, cancellationToken);
        if (returnRequest.Status != ReturnStatuses.Processing)
            throw new InvalidOperationException("Only processing return requests can be completed.");

        // The money goes first: if it fails, the return stays open and can be completed again.
        var order = await _db.OrderHeaders.FirstAsync(o => o.Id == returnRequest.OrderHeaderId, cancellationToken);
        var refund = await RefundReturnAsync(returnRequest, order, request, cancellationToken);

        // From here on the money is settled, so nothing stops when the browser is closed. The return
        // and its stock change together: either both are done or the return stays open.
        cancellationToken = CancellationToken.None;
        var onAccount = order.PaymentStatus == PaymentStatuses.DelayedPayment;
        try
        {
            returnRequest = await ChangeAsync(returnId, async (current, currentOrder) =>
            {
                if (current.Status != ReturnStatuses.Processing)
                    throw new ReturnAlreadyClosedException();

                current.Status = ReturnStatuses.Completed;
                current.CompletedDate = _clock.Now;
                current.RefundAmount = refund?.Amount ?? current.RefundAmount;
                current.RefundTransactionId = refund?.GatewayRefundId ?? request.RefundTransactionId?.Trim();
                if (!onAccount)
                {
                    current.RefundStatus = RefundStatuses.Processed;
                    current.RefundProcessedDate = _clock.Now;
                }

                await SetOrderStatusAsync(currentOrder, OrderStatuses.Returned, "Return Completed", cancellationToken);
                await _inventory.RestoreStockForReturnAsync(returnId, cancellationToken);
            }, cancellationToken);
        }
        catch (ReturnAlreadyClosedException)
        {
            throw new InvalidOperationException("This return was already completed.");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Return #{ReturnId} for order #{OrderId} could not be completed; its stock was not restored.", returnId, order.Id);
            throw new InvalidOperationException(refund is null
                ? "The items could not be put back in stock, so the return is still open. Try again."
                : "The refund is done, but the items could not be put back in stock, so the return is still open. Try again: the money will not be sent twice.");
        }

        return Response(returnRequest, refund switch
        {
            null when onAccount => "Return completed. This order is on account, so no refund was made.",
            null => "Return completed. The order was already fully refunded.",
            { RecordedOnly: true } => "Return completed and refund recorded.",
            _ => "Return completed and refund sent."
        });
    }

    private static string RefundKey(int returnId) => $"return-{returnId}";

    /// <summary>Null when there is no money to give back: already refunded, or a company order on account.</summary>
    private async Task<OrderRefund?> RefundReturnAsync(
        ReturnRequest returnRequest,
        OrderHeader order,
        CompleteReturnRequest request,
        CancellationToken cancellationToken)
    {
        var key = RefundKey(returnRequest.Id);
        var summary = await _refunds.GetSummaryAsync(order, cancellationToken);

        // The money was sent on an earlier try that stopped before the return was closed.
        if (summary.Items.FirstOrDefault(r => r.RequestKey == key && r.Status == OrderRefundStatuses.Succeeded) is { } done)
            return done;

        if (order.PaymentStatus is PaymentStatuses.Refunded or PaymentStatuses.DelayedPayment)
            return null;

        return await _refunds.RefundAsync(
            order.Id,
            new RefundCommand(request.RefundAmount
                ?? Math.Min(await AmountPaidAsync(returnRequest, order, cancellationToken), summary.Refundable))
            {
                Reason = $"Return #{returnRequest.Id}",
                RecordOnly = !request.SendRefund,
                Reference = request.RefundTransactionId,
                ReturnRequestId = returnRequest.Id,
                RequestKey = key
            },
            cancellationToken);
    }

    public async Task<ReturnActionResponse> CancelReturnAsync(
        int returnId,
        CancelReturnRequest request,
        CancellationToken cancellationToken = default)
    {
        var returnRequest = await ChangeAsync(returnId, async (returnRequest, order) =>
        {
            if (returnRequest.Status is ReturnStatuses.Completed or ReturnStatuses.Rejected or ReturnStatuses.Cancelled)
                throw new InvalidOperationException("This return request cannot be cancelled.");
            if (await _db.OrderRefunds.AnyAsync(
                    r => r.ReturnRequestId == returnId && r.Status != OrderRefundStatuses.Failed, cancellationToken))
            {
                throw new InvalidOperationException(
                    "The refund for this return was already made or needs checking, so the return can only be completed.");
            }

            returnRequest.Status = ReturnStatuses.Cancelled;
            returnRequest.AdminNotes = request.AdminNotes?.Trim() ?? returnRequest.AdminNotes;
            if (!string.IsNullOrWhiteSpace(request.Reason))
                returnRequest.RejectionReason = request.Reason.Trim();
            await RestoreOrderStatusAsync(order, "Return Cancelled", cancellationToken);
        }, cancellationToken);

        return Response(returnRequest, "Return request cancelled.");
    }

    private static ReturnActionResponse Response(ReturnRequest returnRequest, string message) =>
        new() { ReturnId = returnRequest.Id, Status = returnRequest.Status, Message = message };

    /// <summary>
    /// One staff step on a return. The order is locked first, so two people cannot take different steps
    /// at the same moment, and the return and its order change together. The customer is told afterwards.
    /// </summary>
    private async Task<ReturnRequest> ChangeAsync(
        int returnId,
        Func<ReturnRequest, OrderHeader, Task> change,
        CancellationToken cancellationToken)
    {
        ReturnRequest returnRequest;
        await using (var transaction = await _db.Database.BeginTransactionAsync(cancellationToken))
        {
            returnRequest = await RequireReturnAsync(returnId, cancellationToken);
            await _db.LockOrderAsync(returnRequest.OrderHeaderId, cancellationToken);
            await _db.Entry(returnRequest).ReloadAsync(cancellationToken);
            var order = await _db.OrderHeaders.FirstAsync(o => o.Id == returnRequest.OrderHeaderId, cancellationToken);
            await _db.Entry(order).ReloadAsync(cancellationToken);

            await change(returnRequest, order);
            await _db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        await _inventory.SendStockAlertsAsync(cancellationToken);
        await TryNotifyCustomerAsync(returnId, cancellationToken);
        return returnRequest;
    }

    private async Task SetOrderStatusAsync(OrderHeader order, string status, string action, CancellationToken cancellationToken)
    {
        var oldStatus = order.OrderStatus;
        order.OrderStatus = status;
        await _db.SaveChangesAsync(cancellationToken);
        await _audit.LogAsync(order.Id, action, oldOrderStatus: oldStatus, newOrderStatus: status, cancellationToken: cancellationToken);
    }

    /// <summary>The return is off, so the order goes back to where it was when the customer asked.</summary>
    private async Task RestoreOrderStatusAsync(OrderHeader order, string action, CancellationToken cancellationToken)
    {
        if (order.OrderStatus is not (OrderStatuses.ReturnRequested or OrderStatuses.ReturnApproved))
            return;

        var before = await _db.OrderAuditLogs.AsNoTracking()
            .Where(l => l.OrderHeaderId == order.Id && l.NewOrderStatus == OrderStatuses.ReturnRequested)
            .OrderByDescending(l => l.Id)
            .Select(l => l.OldOrderStatus)
            .FirstOrDefaultAsync(cancellationToken);
        // Returns from before this was recorded: nearly all were for delivered orders.
        await SetOrderStatusAsync(order, before ?? OrderStatuses.Delivered, action, cancellationToken);
    }

    /// <summary>Adds up every row for the same order line, and what already came back earlier.</summary>
    private async Task EnsureQuantitiesAsync(
        int orderId,
        IReadOnlyList<CreateReturnItemRequest> items,
        CancellationToken cancellationToken)
    {
        var ordered = await _db.OrderDetails.AsNoTracking()
            .Where(d => d.OrderHeaderId == orderId)
            .ToDictionaryAsync(d => d.Id, d => d.Count, cancellationToken);
        var returned = await _db.ReturnRequestItems.AsNoTracking()
            .Where(i => i.ReturnRequest!.OrderHeaderId == orderId && i.ReturnRequest.Status == ReturnStatuses.Completed)
            .GroupBy(i => i.OrderDetailId)
            .Select(g => new { g.Key, Quantity = g.Sum(i => i.Quantity) })
            .ToDictionaryAsync(g => g.Key, g => g.Quantity, cancellationToken);

        foreach (var line in items.GroupBy(i => i.OrderDetailId))
        {
            if (!ordered.TryGetValue(line.Key, out var count))
                throw new InvalidOperationException($"Order line {line.Key} not found.");
            if (line.Sum(i => (long)i.Quantity) > count - returned.GetValueOrDefault(line.Key))
                throw new InvalidOperationException("Return quantity cannot exceed ordered quantity.");
        }
    }

    /// <summary>What the customer paid for the returned goods: their price less their part of the promo discount.</summary>
    private static decimal AmountPaid(
        OrderHeader order,
        IReadOnlyCollection<OrderDetail> orderDetails,
        IEnumerable<ReturnRequestItem> items)
    {
        var discounts = PromoShares.OfLines(order, orderDetails);
        return items
            .GroupBy(i => i.OrderDetailId)
            .Sum(g => PromoShares.PaidFor(orderDetails.First(d => d.Id == g.Key), discounts[g.Key], g.Sum(i => i.Quantity)));
    }

    private async Task<decimal> AmountPaidAsync(ReturnRequest returnRequest, OrderHeader order, CancellationToken cancellationToken)
    {
        var details = await _db.OrderDetails.AsNoTracking().Where(d => d.OrderHeaderId == order.Id).ToListAsync(cancellationToken);
        var items = await _db.ReturnRequestItems.AsNoTracking()
            .Where(i => i.ReturnRequestId == returnRequest.Id)
            .ToListAsync(cancellationToken);
        return AmountPaid(order, details, items);
    }

    private async Task<OrderHeader> ResolveOrderForReturnAsync(
        int orderId,
        string? userId,
        string? accessToken,
        CancellationToken cancellationToken)
    {
        var order = await _db.OrderHeaders.FirstOrDefaultAsync(o => o.Id == orderId, cancellationToken);
        if (order is null)
            throw new InvalidOperationException("Order not found or access denied.");

        // Account orders: only their signed-in owner. Guest orders: the secure link token.
        var isOwner = !string.IsNullOrEmpty(userId) && order.ApplicationUserId == userId && !order.IsGuestOrder;
        if (isOwner || _accessTokens.IsValid(order.Id, order.ApplicationUserId, order.Email, accessToken))
            return order;

        if (string.IsNullOrEmpty(userId) && string.IsNullOrWhiteSpace(accessToken))
            throw new InvalidOperationException("Open the secure link from your order email to request a return.");

        throw new InvalidOperationException("Order not found or access denied.");
    }

    private async Task EnsureReturnEligibleAsync(OrderHeader order, CancellationToken cancellationToken)
    {
        var hasActive = await _db.ReturnRequests.AnyAsync(
            r => r.OrderHeaderId == order.Id
                 && (r.Status == ReturnStatuses.Pending
                     || r.Status == ReturnStatuses.Approved
                     || r.Status == ReturnStatuses.Processing),
            cancellationToken);

        var blockReason = ReturnEligibility.BlockReason(
            order.OrderStatus, order.ShippingDate, order.DeliveredDate, _clock.Now, hasActive);
        if (blockReason is not null)
            throw new InvalidOperationException(blockReason);
    }

    private async Task<ReturnRequest> RequireReturnAsync(int returnId, CancellationToken cancellationToken) =>
        await _db.ReturnRequests.FirstOrDefaultAsync(r => r.Id == returnId, cancellationToken)
        ?? throw new InvalidOperationException("Return request not found.");

    private async Task<ReturnRequestDto> MapReturnAsync(
        int returnId,
        CancellationToken cancellationToken,
        RefundSummary? orderRefunds = null)
    {
        var returnRequest = await _db.ReturnRequests
            .AsNoTracking()
            .Include(r => r.Items)
            .Include(r => r.OrderHeader!.Details)
            .FirstAsync(r => r.Id == returnId, cancellationToken);

        var details = returnRequest.OrderHeader!.Details.ToDictionary(d => d.Id);
        var names = await _db.NameLinesAsync(details.Values, cancellationToken);

        // Returns opened before the promo discount was counted get the right amount while they are open.
        var paid = AmountPaid(returnRequest.OrderHeader, details.Values, returnRequest.Items);
        var refundAmount = returnRequest.Status is ReturnStatuses.Pending or ReturnStatuses.Approved or ReturnStatuses.Processing
            ? paid
            : returnRequest.RefundAmount;
        var promoDiscount = returnRequest.Items.Sum(i => i.ReturnPrice * i.Quantity) - paid;

        var items = returnRequest.Items.Select(i =>
        {
            details.TryGetValue(i.OrderDetailId, out var detail);
            var productId = detail?.ProductId ?? 0;
            var name = names.GetValueOrDefault(i.OrderDetailId);

            return new ReturnItemDto
            {
                Id = i.Id,
                OrderDetailId = i.OrderDetailId,
                ProductId = productId,
                ProductTitle = name?.Title ?? $"Product #{productId}",
                ProductTitleAr = name?.TitleAr,
                VariantName = name?.VariantName,
                VariantNameAr = name?.VariantNameAr,
                ComboName = name?.ComboName,
                ComboNameAr = name?.ComboNameAr,
                Contents = name?.Contents ?? [],
                Quantity = i.Quantity,
                ReturnPrice = i.ReturnPrice,
                ItemReason = i.ItemReason,
                ItemCondition = i.ItemCondition
            };
        }).ToList();

        return new ReturnRequestDto
        {
            Id = returnRequest.Id,
            OrderId = returnRequest.OrderHeaderId,
            Status = returnRequest.Status,
            RequestDate = returnRequest.RequestDate,
            Reason = returnRequest.Reason,
            AdditionalNotes = returnRequest.AdditionalNotes,
            RejectionReason = returnRequest.RejectionReason,
            RefundAmount = refundAmount,
            PromoDiscount = promoDiscount > 0 && refundAmount == paid ? promoDiscount : null,
            RefundStatus = returnRequest.RefundStatus,
            Items = items,
            OrderRefundableAmount = orderRefunds?.Refundable,
            CanSendRefund = orderRefunds?.CanSend,
            RefundedAmount = orderRefunds?.Items
                .FirstOrDefault(r => r.RequestKey == RefundKey(returnId) && r.Status == OrderRefundStatuses.Succeeded)?.Amount
        };
    }

    private async Task TryNotifyCustomerAsync(int returnId, CancellationToken cancellationToken)
    {
        try
        {
            var returnRequest = await _db.ReturnRequests
                .AsNoTracking()
                .FirstOrDefaultAsync(r => r.Id == returnId, cancellationToken);

            if (returnRequest is null)
                return;

            var customerEmail = returnRequest.Email;
            if (string.IsNullOrWhiteSpace(customerEmail) && !string.IsNullOrEmpty(returnRequest.ApplicationUserId))
            {
                customerEmail = await _db.Users
                    .AsNoTracking()
                    .Where(u => u.Id == returnRequest.ApplicationUserId)
                    .Select(u => u.Email)
                    .FirstOrDefaultAsync(cancellationToken);
            }

            if (string.IsNullOrWhiteSpace(customerEmail))
                return;

            var subject = returnRequest.Status switch
            {
                ReturnStatuses.Approved => $"Return request #{returnRequest.Id} approved",
                ReturnStatuses.Rejected => $"Return request #{returnRequest.Id} rejected",
                ReturnStatuses.Processing => $"Return request #{returnRequest.Id} received",
                ReturnStatuses.Completed => $"Return request #{returnRequest.Id} completed",
                _ => $"Return request #{returnRequest.Id} submitted"
            };

            var body = $"""
                <p>Hello,</p>
                <p>Your return request <strong>#{returnRequest.Id}</strong> for order <strong>#{returnRequest.OrderHeaderId}</strong> is now <strong>{returnRequest.Status}</strong>.</p>
                {(returnRequest.RejectionReason is not null ? $"<p>Reason: {System.Net.WebUtility.HtmlEncode(returnRequest.RejectionReason)}</p>" : "")}
                {(returnRequest.RefundAmount is not null && returnRequest.Status == ReturnStatuses.Completed
                    ? $"<p>Refund amount: AED {returnRequest.RefundAmount:N2}</p>"
                    : "")}
                <p>Thank you,<br/>Ideal Weight Nutrition</p>
                """;

            await _email.SendAsync(customerEmail, subject, body, cancellationToken);
        }
        catch
        {
            // Email failures must not block return workflow.
        }
    }

    /// <summary>Someone else completed the return first.</summary>
    private sealed class ReturnAlreadyClosedException : Exception;
}
