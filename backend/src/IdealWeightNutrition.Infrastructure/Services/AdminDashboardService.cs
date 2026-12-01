using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Contracts.Admin;
using IdealWeightNutrition.Contracts.Orders;
using IdealWeightNutrition.Domain.Catalogue;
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

        // All the scalar counts in ONE round trip (each was its own query before; the database is
        // remote, so round trips dominate). SELECT 1 is just a one-row source for the subqueries.
        var counts = await _db.Database
            .SqlQuery<int>($"SELECT 1 AS [Value]")
            .Select(_ => new
            {
                OrdersToday = _db.OrderHeaders.Count(o => o.OrderDate >= todayStart && o.OrderDate < tomorrowStart),
                RevenueToday = _db.OrderHeaders
                    .Where(o => o.OrderDate >= todayStart && o.OrderDate < tomorrowStart)
                    .Sum(o => (double?)o.OrderTotal),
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
            .GroupBy(o => o.OrderStatus ?? OrderStatuses.Pending)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);
        int CountOrders(Func<string, bool> match) => orderStatusCounts.Where(c => match(c.Status)).Sum(c => c.Count);

        return new AdminDashboardDto
        {
            OrdersToday = counts.OrdersToday,
            RevenueToday = counts.RevenueToday ?? 0,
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
            OrdersPending = CountOrders(s => s == OrderStatuses.Pending),
            OrdersApproved = CountOrders(s => s is OrderStatuses.Approved or OrderStatuses.Paid),
            OrdersProcessing = CountOrders(s => s == OrderStatuses.Processing),
            OrdersShipped = CountOrders(s => s == OrderStatuses.Shipped),
            OrdersDelivered = CountOrders(s => s == OrderStatuses.Delivered),
            OrdersCancelled = CountOrders(s => s == OrderStatuses.Cancelled),
            RecentOrders = recentOrders
        };
    }
}
