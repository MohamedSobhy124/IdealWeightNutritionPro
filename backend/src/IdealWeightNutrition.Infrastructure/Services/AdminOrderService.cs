using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Contracts.Orders;
using IdealWeightNutrition.Domain.Checkout;
using IdealWeightNutrition.Domain.Constants;
using IdealWeightNutrition.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace IdealWeightNutrition.Infrastructure.Services;

internal sealed class AdminOrderService : IAdminOrderService
{
    private readonly AppDbContext _db;
    private readonly IOrderGateway _gateway;
    private readonly IOrderRefundService _refunds;

    public AdminOrderService(AppDbContext db, IOrderGateway gateway, IOrderRefundService refunds)
    {
        _db = db;
        _gateway = gateway;
        _refunds = refunds;
    }

    public async Task<AdminOrderListResponse> ListOrdersAsync(
        AdminOrderQuery query,
        CancellationToken cancellationToken = default)
    {
        var page = Math.Max(1, query.Page);
        var pageSize = Math.Clamp(query.PageSize, 1, 100);

        var filtered = BuildQuery(query);
        var total = await filtered.CountAsync(cancellationToken);

        var descending = ListOrder.Descending(query.Dir);
        var sorted = query.Sort?.ToLowerInvariant() switch
        {
            "id" => filtered.By(o => o.Id, descending),
            "ordertotal" => filtered.By(o => o.OrderTotal, descending).ThenByDescending(o => o.Id),
            _ => filtered.OrderByDescending(o => o.OrderDate).ThenByDescending(o => o.Id)
        };

        var items = await sorted
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(o => new AdminOrderListItemDto
            {
                Id = o.Id,
                OrderDate = o.OrderDate,
                CustomerName = o.Name,
                Email = o.Email,
                OrderStatus = o.OrderStatus ?? OrderStatuses.Pending,
                PaymentStatus = o.PaymentStatus ?? PaymentStatuses.Pending,
                OrderTotal = o.OrderTotal,
                City = o.City,
                IsGuestOrder = o.IsGuestOrder
            })
            .ToListAsync(cancellationToken);

        return new AdminOrderListResponse
        {
            Items = items,
            TotalCount = total,
            Page = page,
            PageSize = pageSize
        };
    }

    public async Task<byte[]> ExportCsvAsync(
        AdminOrderQuery query,
        CancellationToken cancellationToken = default)
    {
        // Only the columns of the file, one row at a time.
        var orders = BuildQuery(query)
            .OrderByDescending(o => o.Id)
            .Select(o => new
            {
                o.Id, o.Name, o.Email, o.PhoneNumber, o.OrderDate, o.PaymentMethod, o.OrderStatus, o.PaymentStatus,
                o.OrderTotal, o.DiscountAmount, Goods = o.OrderSubtotal ?? o.Details.Sum(d => d.Price * d.Count)
            })
            .AsAsyncEnumerable()
            .WithCancellation(cancellationToken);

        var rows = new List<string>();
        await foreach (var order in orders)
        {
            // The same amounts as on the invoice.
            var amounts = OrderAmounts.Of(order.OrderTotal, order.Goods, order.DiscountAmount);
            rows.Add(CsvText.Row(
                order.Id,
                order.Name,
                order.Email ?? string.Empty,
                order.PhoneNumber,
                order.OrderDate,
                order.PaymentMethod ?? string.Empty,
                amounts.Paid - amounts.Vat,
                amounts.Vat,
                amounts.Paid,
                amounts.Total,
                order.OrderStatus ?? string.Empty,
                order.PaymentStatus ?? string.Empty,
                amounts.Discount,
                amounts.Delivery));
        }

        return CsvText.File(
            "Order ID,Customer Name,Email,Phone,Order Date,Payment Method,Total Without VAT,VAT Amount,Total Inc VAT,Total(include delivery),Order Status,Payment Status,Promo Discount,Delivery",
            rows);
    }

    public Task<byte[]> ExportProductProfitsCsvAsync(
        DateTime? dateFrom,
        DateTime? dateTo,
        CancellationToken cancellationToken = default) =>
        ProductProfitReport.BuildAsync(_db, dateFrom, dateTo, cancellationToken);

    public async Task<AdminOrderStatisticsDto> GetStatisticsAsync(CancellationToken cancellationToken = default)
    {
        // Grouped in SQL instead of loading the status of every order ever placed.
        var counts = await _db.OrderHeaders.AsNoTracking()
            .GroupBy(o => o.OrderStatus == null || o.OrderStatus == "" ? OrderStatuses.Pending : o.OrderStatus)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);
        int Count(string[] group) => counts.Where(c => group.Contains(c.Status)).Sum(c => c.Count);

        return new AdminOrderStatisticsDto
        {
            All = counts.Sum(c => c.Count),
            ReadyToProcess = await _db.ReadyToProcess().CountAsync(cancellationToken),
            Pending = Count(OrderGroups.Pending),
            Approved = Count(OrderGroups.Paid),
            Processing = Count(OrderGroups.Processing),
            Shipped = Count(OrderGroups.Shipped),
            Delivered = Count(OrderGroups.Delivered),
            Cancelled = Count(OrderGroups.Cancelled),
            Returned = Count(OrderGroups.Returned)
        };
    }

    public async Task<IReadOnlyList<AdminOrderAuditLogDto>> GetAuditLogsAsync(
        int orderId,
        CancellationToken cancellationToken = default) =>
        await _db.OrderAuditLogs.AsNoTracking()
            .Where(l => l.OrderHeaderId == orderId && !l.IsDeleted)
            .OrderByDescending(l => l.ActionDate)
            .Select(l => new AdminOrderAuditLogDto
            {
                Id = l.Id,
                OrderHeaderId = l.OrderHeaderId,
                Action = l.Action,
                ActionDetails = l.ActionDetails,
                PerformedByUserId = l.PerformedByUserId,
                PerformedByUserEmail = l.PerformedByUserEmail,
                OldOrderStatus = l.OldOrderStatus,
                NewOrderStatus = l.NewOrderStatus,
                OldPaymentStatus = l.OldPaymentStatus,
                NewPaymentStatus = l.NewPaymentStatus,
                ActionDate = l.ActionDate,
                IpAddress = l.IpAddress,
                UserAgent = l.UserAgent
            })
            .ToListAsync(cancellationToken);

    private IQueryable<OrderHeader> BuildQuery(AdminOrderQuery query)
    {
        var status = query.Status?.Trim();
        var q = (status == OrderGroups.ReadyFilter ? _db.ReadyToProcess() : _db.OrderHeaders).AsNoTracking();

        if (!string.IsNullOrEmpty(status)
            && status != OrderGroups.ReadyFilter
            && !string.Equals(status, "all", StringComparison.OrdinalIgnoreCase))
        {
            q = q.Where(OrderGroups.HasStatus(status));
        }

        // Orders without a payment status are shown as Pending, so the filter finds them too.
        if (query.PaymentStatus == PaymentStatuses.Pending)
            q = q.Where(o => o.PaymentStatus == null || o.PaymentStatus == "" || o.PaymentStatus == PaymentStatuses.Pending);
        else if (!string.IsNullOrWhiteSpace(query.PaymentStatus))
            q = q.Where(o => o.PaymentStatus == query.PaymentStatus);

        if (!string.IsNullOrWhiteSpace(query.PaymentMethod))
            q = q.Where(o => o.PaymentMethod == query.PaymentMethod);

        if (query.DateFrom is not null)
            q = q.Where(o => o.OrderDate >= query.DateFrom.Value.Date);

        if (query.DateTo is not null)
        {
            var end = query.DateTo.Value.Date.AddDays(1);
            q = q.Where(o => o.OrderDate < end);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.Trim().ToLowerInvariant();
            var isAmount = AmountSearch.TryParse(term, out var from, out var to);
            q = q.Where(o =>
                o.Id.ToString().Contains(term)
                || (o.Name != null && o.Name.ToLower().Contains(term))
                || (o.Email != null && o.Email.ToLower().Contains(term))
                || (o.PhoneNumber != null && o.PhoneNumber.Contains(term))
                || (o.OrderStatus != null && o.OrderStatus.ToLower().Contains(term))
                || (o.PaymentStatus != null && o.PaymentStatus.ToLower().Contains(term))
                || (o.PaymentMethod != null && o.PaymentMethod.ToLower().Contains(term))
                || (isAmount && Math.Round(o.OrderTotal, 2) >= from && Math.Round(o.OrderTotal, 2) < to));
        }

        return q;
    }

    public async Task<AdminOrderDetailDto?> GetOrderAsync(int orderId, bool isAdmin, CancellationToken cancellationToken = default)
    {
        var order = await _db.OrderHeaders
            .AsNoTracking()
            .Include(o => o.Details)
            .FirstOrDefaultAsync(o => o.Id == orderId, cancellationToken);

        return order is null ? null : await MapOrderAsync(order, isAdmin, cancellationToken);
    }

    private async Task<AdminOrderDetailDto> MapOrderAsync(
        OrderHeader order,
        bool isAdmin,
        CancellationToken cancellationToken)
    {
        var names = await _db.NameLinesAsync(order.Details.ToList(), cancellationToken);

        var items = order.Details.Select(d =>
        {
            var name = names[d.Id];
            return new OrderLineDto
            {
                OrderDetailId = d.Id,
                ProductId = d.ProductId,
                ProductVariantId = d.ProductVariantId,
                Title = name.Title,
                TitleAr = name.TitleAr,
                VariantName = name.VariantName,
                VariantNameAr = name.VariantNameAr,
                ComboName = name.ComboName,
                ComboNameAr = name.ComboNameAr,
                Contents = name.Contents,
                Slug = name.Slug,
                Quantity = d.Count,
                UnitPrice = d.Price,
                LineTotal = d.Price * d.Count,
                StockShort = d.StockShort
            };
        }).ToList();

        var amounts = OrderAmounts.Of(order);
        var shippingDate = order.ShippingDate == DateTime.MinValue ? (DateTime?)null : order.ShippingDate;
        var refunds = await _refunds.GetSummaryAsync(order, cancellationToken);

        return new AdminOrderDetailDto
        {
            Id = order.Id,
            OrderDate = order.OrderDate,
            ShippingDate = shippingDate,
            OrderStatus = order.OrderStatus ?? OrderStatuses.Pending,
            PaymentStatus = order.PaymentStatus ?? PaymentStatuses.Pending,
            PaymentMethod = order.PaymentMethod,
            OrderTotal = order.OrderTotal,
            OrderSubtotal = amounts.Goods,
            DiscountAmount = order.DiscountAmount,
            PromoCodeText = order.PromoCodeText,
            Shipping = amounts.Delivery,
            Name = order.Name,
            Email = order.Email,
            PhoneNumber = order.PhoneNumber,
            StreetAddress = order.StreetAddress,
            City = order.City,
            Area = order.Area,
            TrackingNumber = order.TrackingNumber,
            Carrier = order.Carrier,
            IsGuestOrder = order.IsGuestOrder,
            Items = items,
            AllowedActions = OrderRules.Allowed(refunds.StateOf(order), isAdmin),
            RefundedAmount = refunds.Refunded,
            RefundableAmount = refunds.Refundable,
            CanSendRefund = _gateway.CanRefund(order),
            PaymentUnconfirmedSince = order.PaymentStatus == PaymentStatuses.Pending ? order.PaymentCheckAlertAt : null,
            AskRestock = !OrderRules.IsBeforeShipping(order.OrderStatus) && order.OrderStatus != OrderStatuses.Cancelled,
            Refunds = refunds.Items.Select(r => new OrderRefundDto
            {
                Id = r.Id,
                Amount = r.Amount,
                Status = _refunds.IsStuck(r) ? OrderRefundStatuses.NeedsCheck : r.Status,
                RecordedOnly = r.RecordedOnly,
                ReturnRequestId = r.ReturnRequestId,
                GatewayRefundId = r.GatewayRefundId,
                Reason = r.Reason,
                Note = r.Note,
                CreatedByEmail = r.CreatedByEmail,
                CreatedAt = r.CreatedAt
            }).ToList()
        };
    }
}
