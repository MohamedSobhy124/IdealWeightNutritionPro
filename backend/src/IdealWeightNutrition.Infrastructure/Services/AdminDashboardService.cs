using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Contracts.Admin;
using IdealWeightNutrition.Contracts.Orders;
using IdealWeightNutrition.Domain.Catalogue;
using IdealWeightNutrition.Domain.Checkout;
using IdealWeightNutrition.Domain.Constants;
using IdealWeightNutrition.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace IdealWeightNutrition.Infrastructure.Services;

internal sealed class AdminDashboardService : IAdminDashboardService
{
    private readonly AppDbContext _db;
    private readonly IDateTimeProvider _clock;

    public AdminDashboardService(AppDbContext db, IDateTimeProvider clock)
    {
        _db = db;
        _clock = clock;
    }

    public async Task<AdminDashboardDto> GetDashboardAsync(CancellationToken cancellationToken = default)
    {
        var todayStart = _clock.Now.Date;
        var tomorrowStart = todayStart.AddDays(1);

        var now = _clock.Now;
        var readyToProcess = _db.ReadyToProcess();

        // All the scalar counts in ONE round trip (each was its own query before; the database is
        // remote, so round trips dominate). SELECT 1 is just a one-row source for the subqueries.
        var counts = await _db.Database
            .SqlQuery<int>($"SELECT 1 AS [Value]")
            .Select(_ => new
            {
                OrdersToday = _db.OrderHeaders.Count(o => o.OrderDate >= todayStart && o.OrderDate < tomorrowStart),
                // Counted on the day the money moves, so cash orders count when they are delivered.
                ReceivedToday = _db.OrderHeaders
                    .Where(o => o.PaymentDate >= todayStart && o.PaymentDate < tomorrowStart
                        && (o.PaymentStatus == PaymentStatuses.Paid
                            || o.PaymentStatus == PaymentStatuses.PartiallyRefunded
                            || o.PaymentStatus == PaymentStatuses.Refunded))
                    .Sum(o => (double?)o.OrderTotal),
                RefundedToday = _db.OrderRefunds
                    .Where(r => r.Status == OrderRefundStatuses.Succeeded
                        && r.CompletedAt >= todayStart && r.CompletedAt < tomorrowStart)
                    .Sum(r => (decimal?)r.Amount),
                ReadyToProcess = readyToProcess.Count(),
                PendingReturns = _db.ReturnRequests.Count(r => r.Status == ReturnStatuses.Pending),
                ActiveReturns = _db.ReturnRequests.Count(
                    r => r.Status == ReturnStatuses.Pending
                         || r.Status == ReturnStatuses.Approved
                         || r.Status == ReturnStatuses.Processing),
                SimpleOut = _db.Products.Count(p => !p.IsDeleted && p.ProductType == ProductType.Simple
                    && p.StockQuantity == 0),
                SimpleLow = _db.Products.Count(p => !p.IsDeleted && p.ProductType == ProductType.Simple
                    && p.StockQuantity > 0 && p.StockQuantity <= p.MinimumStockAlert),
                VariantOut = _db.Set<ProductVariant>().Count(v => !v.IsDeleted && v.StockQuantity == 0
                    && _db.Products.Any(p => p.Id == v.ProductId && !p.IsDeleted && p.ProductType == ProductType.Variable)),
                VariantLow = _db.Set<ProductVariant>().Count(v => !v.IsDeleted
                    && v.StockQuantity > 0 && v.StockQuantity <= v.MinimumStockAlert
                    && _db.Products.Any(p => p.Id == v.ProductId && !p.IsDeleted && p.ProductType == ProductType.Variable)),
                ActiveFlashSales = _db.FlashSales.Count(
                    f => !f.IsDeleted && f.IsActive && f.StartDate <= now && f.EndDate >= now),
                ActiveComboOffers = _db.ComboOffers.Count(
                    c => !c.IsDeleted && c.IsActive && c.StartDate <= now && c.EndDate >= now),
                PublishedBlogPosts = _db.BlogPosts.Count(b => !b.IsDeleted),
                HiddenBlogPosts = _db.BlogPosts.Count(b => b.IsDeleted),
                ActiveServices = _db.ServiceSubscriptions.Count(s => s.IsActive),
                ActiveCities = _db.Cities.Count(c => c.IsActive),
                PendingStockNotifications = _db.StockNotifications.Count(s => !s.IsDeleted && s.IsActive && !s.IsNotified)
            })
            .FirstAsync(cancellationToken);

        var recentOrders = await _db.OrderHeaders
            .AsNoTracking()
            .OrderByDescending(o => o.OrderDate)
            .Take(8)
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

        // Grouped counts instead of loading every service purchase and every order status.
        var servicePurchaseCounts = await _db.ServicePurchases.AsNoTracking()
            .GroupBy(p => p.PaymentStatus)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);
        int CountPurchases(string status) => servicePurchaseCounts
            .Where(c => string.Equals(c.Status, status, StringComparison.OrdinalIgnoreCase))
            .Sum(c => c.Count);

        var orderStatusCounts = await _db.OrderHeaders.AsNoTracking()
            .GroupBy(o => o.OrderStatus == null || o.OrderStatus == "" ? OrderStatuses.Pending : o.OrderStatus)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);
        int CountOrders(string[] group) => orderStatusCounts.Where(c => group.Contains(c.Status)).Sum(c => c.Count);

        return new AdminDashboardDto
        {
            OrdersToday = counts.OrdersToday,
            RevenueToday = Math.Round((counts.ReceivedToday ?? 0) - (double)(counts.RefundedToday ?? 0), 2),
            PendingReturns = counts.PendingReturns,
            ActiveReturns = counts.ActiveReturns,
            LowStockProducts = counts.SimpleLow + counts.VariantLow,
            OutOfStockProducts = counts.SimpleOut + counts.VariantOut,
            ActiveFlashSales = counts.ActiveFlashSales,
            ActiveComboOffers = counts.ActiveComboOffers,
            PublishedBlogPosts = counts.PublishedBlogPosts,
            HiddenBlogPosts = counts.HiddenBlogPosts,
            ActiveServices = counts.ActiveServices,
            ActiveCities = counts.ActiveCities,
            PendingStockNotifications = counts.PendingStockNotifications,
            ServicePurchasesTotal = servicePurchaseCounts.Sum(c => c.Count),
            ServicePurchasesPending = CountPurchases("Pending"),
            ServicePurchasesApproved = CountPurchases("Approved"),
            ServicePurchasesRejected = CountPurchases("Rejected"),
            OrdersTotal = orderStatusCounts.Sum(c => c.Count),
            OrdersReadyToProcess = counts.ReadyToProcess,
            OrdersPending = CountOrders(OrderGroups.Pending),
            OrdersApproved = CountOrders(OrderGroups.Paid),
            OrdersProcessing = CountOrders(OrderGroups.Processing),
            OrdersShipped = CountOrders(OrderGroups.Shipped),
            OrdersDelivered = CountOrders(OrderGroups.Delivered),
            OrdersCancelled = CountOrders(OrderGroups.Cancelled),
            OrdersReturned = CountOrders(OrderGroups.Returned),
            RecentOrders = recentOrders
        };
    }
}
