using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Contracts.Orders;
using IdealWeightNutrition.Domain.Constants;
using IdealWeightNutrition.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using IdealWeightNutrition.Domain.Identity;

namespace IdealWeightNutrition.Infrastructure.Services;

internal sealed class OrderService : IOrderService
{
    private static readonly TimeSpan ResendCooldown = TimeSpan.FromMinutes(5);

    private readonly AppDbContext _db;
    private readonly UserManager<ApplicationUser> _users;
    private readonly IOrderAccessTokenService _accessTokens;
    private readonly IOrderNotificationService _notifications;
    private readonly IDistributedCache _cache;
    private readonly ILogger<OrderService> _logger;
    private readonly IDateTimeProvider _clock;

    public OrderService(
        AppDbContext db,
        UserManager<ApplicationUser> users,
        IOrderAccessTokenService accessTokens,
        IOrderNotificationService notifications,
        IDistributedCache cache,
        ILogger<OrderService> logger,
        IDateTimeProvider clock)
    {
        _clock = clock;
        _db = db;
        _users = users;
        _accessTokens = accessTokens;
        _notifications = notifications;
        _cache = cache;
        _logger = logger;
    }

    public async Task<IReadOnlyList<OrderSummaryDto>> ListUserOrdersAsync(
        string userId,
        CancellationToken cancellationToken = default)
    {
        var orders = await _db.OrderHeaders
            .AsNoTracking()
            .Where(o => o.ApplicationUserId == userId)
            .OrderByDescending(o => o.OrderDate)
            .Take(50)
            .Select(o => new { o.Id, o.OrderDate, o.OrderStatus, o.PaymentStatus, o.OrderTotal, o.ShippingDate, o.DeliveredDate })
            .ToListAsync(cancellationToken);

        var orderIds = orders.Select(o => o.Id).ToList();
        var withActiveReturn = await ActiveReturnOrderIdsAsync(orderIds, cancellationToken);
        var now = _clock.Now;

        return orders.Select(o => new OrderSummaryDto
        {
            Id = o.Id,
            OrderDate = o.OrderDate,
            OrderStatus = o.OrderStatus ?? "Pending",
            PaymentStatus = o.PaymentStatus ?? "Pending",
            OrderTotal = o.OrderTotal,
            CanRequestReturn = ReturnEligibility.BlockReason(
                o.OrderStatus, o.ShippingDate, o.DeliveredDate, now, withActiveReturn.Contains(o.Id)) is null,
            ReturnDeadline = ReturnEligibility.Deadline(o.OrderStatus, o.ShippingDate, o.DeliveredDate)
        }).ToList();
    }

    private async Task<HashSet<int>> ActiveReturnOrderIdsAsync(
        IReadOnlyCollection<int> orderIds,
        CancellationToken cancellationToken)
    {
        if (orderIds.Count == 0)
            return [];

        var ids = await _db.ReturnRequests
            .AsNoTracking()
            .Where(r => orderIds.Contains(r.OrderHeaderId)
                        && (r.Status == ReturnStatuses.Pending
                            || r.Status == ReturnStatuses.Approved
                            || r.Status == ReturnStatuses.Processing))
            .Select(r => r.OrderHeaderId)
            .Distinct()
            .ToListAsync(cancellationToken);

        return ids.ToHashSet();
    }

    public async Task<OrderDto?> GetOrderAsync(
        int orderId,
        string? userId,
        string? accessToken,
        CancellationToken cancellationToken = default)
    {
        var order = await _db.OrderHeaders
            .AsNoTracking()
            .Include(o => o.Details)
            .FirstOrDefaultAsync(o => o.Id == orderId, cancellationToken);

        if (order is null)
            return null;

        var isOwner = !string.IsNullOrEmpty(userId) && order.ApplicationUserId == userId;
        if (!isOwner && !_accessTokens.IsValid(order.Id, order.ApplicationUserId, order.Email, accessToken))
            return null;

        return await MapOrderAsync(order, cancellationToken);
    }

    public async Task ResendOrderLinkAsync(TrackOrderRequest request, CancellationToken cancellationToken = default)
    {
        if (request.OrderId <= 0 || string.IsNullOrWhiteSpace(request.Email))
            return;

        var email = request.Email.Trim().ToLowerInvariant();
        var order = await _db.OrderHeaders
            .AsNoTracking()
            .Where(o => o.Id == request.OrderId)
            .Select(o => new { o.Id, o.ApplicationUserId, o.Email })
            .FirstOrDefaultAsync(cancellationToken);

        if (order is null)
            return;

        var matches = order.Email?.Trim().ToLowerInvariant() == email;
        if (!matches && !string.IsNullOrEmpty(order.ApplicationUserId))
        {
            var userEmail = await _users.Users
                .AsNoTracking()
                .Where(u => u.Id == order.ApplicationUserId)
                .Select(u => u.Email)
                .FirstOrDefaultAsync(cancellationToken);
            matches = userEmail?.Trim().ToLowerInvariant() == email;
        }

        if (!matches)
            return;

        // One resend per order per cooldown window, so the form can't be used to flood an inbox.
        var cooldownKey = $"order-link-resend:{order.Id}";
        if (await _cache.GetStringAsync(cooldownKey, cancellationToken) is not null)
            return;

        await _cache.SetStringAsync(
            cooldownKey,
            "1",
            new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = ResendCooldown },
            cancellationToken);

        try
        {
            await _notifications.SendOrderConfirmationAsync(order.Id, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to resend order link for order #{OrderId}", order.Id);
        }
    }

    private async Task<OrderDto> MapOrderAsync(
        Domain.Checkout.OrderHeader order,
        CancellationToken cancellationToken)
    {
        var names = await _db.NameLinesAsync(order.Details.ToList(), cancellationToken);
        var promoShares = PromoShares.OfLines(order, order.Details);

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
                ComboOfferId = d.ComboOfferId,
                ComboName = name.ComboName,
                ComboNameAr = name.ComboNameAr,
                Contents = name.Contents,
                Slug = name.Slug,
                Quantity = d.Count,
                UnitPrice = d.Price,
                LineTotal = d.Price * d.Count,
                PromoDiscount = (double)promoShares[d.Id]
            };
        }).ToList();

        var subtotal = order.OrderSubtotal ?? items.Sum(i => i.LineTotal);
        var hasActiveReturn = (await ActiveReturnOrderIdsAsync([order.Id], cancellationToken)).Count > 0;
        var shipping = Math.Max(0, order.OrderTotal - subtotal + (order.DiscountAmount ?? 0));

        return new OrderDto
        {
            Id = order.Id,
            OrderDate = order.OrderDate,
            OrderStatus = order.OrderStatus ?? "Pending",
            PaymentStatus = order.PaymentStatus ?? "Pending",
            PaymentMethod = order.PaymentMethod,
            OrderTotal = order.OrderTotal,
            OrderSubtotal = subtotal,
            Shipping = shipping,
            Name = order.Name,
            Email = order.Email,
            PhoneNumber = order.PhoneNumber,
            StreetAddress = order.StreetAddress,
            City = order.City,
            Area = order.Area,
            Items = items,
            CanRequestReturn = ReturnEligibility.BlockReason(
                order.OrderStatus, order.ShippingDate, order.DeliveredDate, _clock.Now, hasActiveReturn) is null,
            ReturnDeadline = ReturnEligibility.Deadline(order.OrderStatus, order.ShippingDate, order.DeliveredDate)
        };
    }
}
