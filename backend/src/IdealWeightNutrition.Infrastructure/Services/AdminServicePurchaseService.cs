using IdealWeightNutrition.Domain.Constants;
using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Contracts.Admin;
using IdealWeightNutrition.Domain.Identity;
using IdealWeightNutrition.Domain.Services;
using IdealWeightNutrition.Infrastructure.Persistence;
using IdealWeightNutrition.Utility;
using Microsoft.EntityFrameworkCore;

namespace IdealWeightNutrition.Infrastructure.Services;

internal sealed class AdminServicePurchaseService : IAdminServicePurchaseService
{
    private readonly AppDbContext _db;
    private readonly IPromoCodeService _promoCodes;

    public AdminServicePurchaseService(AppDbContext db, IPromoCodeService promoCodes)
    {
        _db = db;
        _promoCodes = promoCodes;
    }

    public async Task<AdminServicePurchaseListResponse> ListAsync(
        AdminServicePurchaseQuery query,
        CancellationToken cancellationToken = default)
    {
        var page = Math.Max(1, query.Page);
        var pageSize = Math.Clamp(query.PageSize, 1, 100);

        var filtered = BuildQuery(query);
        var total = await filtered.CountAsync(cancellationToken);
        var descending = ListOrder.Descending(query.Dir);
        var sorted = query.Sort?.ToLowerInvariant() switch
        {
            "id" => filtered.By(p => p.Id, descending),
            "totalamount" => filtered.By(p => p.TotalAmount, descending).ThenByDescending(p => p.Id),
            _ => filtered.OrderByDescending(p => p.PurchaseDate).ThenByDescending(p => p.Id)
        };
        var pageItems = await sorted
            .Include(p => p.ServiceSubscription)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        var items = await MapListAsync(pageItems, cancellationToken);

        return new AdminServicePurchaseListResponse
        {
            Items = items,
            TotalCount = total,
            Page = page,
            PageSize = pageSize
        };
    }

    public async Task<AdminServicePurchaseDetailDto?> GetAsync(int id, CancellationToken cancellationToken = default)
    {
        var purchase = await _db.ServicePurchases.AsNoTracking()
            .Include(p => p.ServiceSubscription)
            .FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

        if (purchase is null)
            return null;

        var list = await MapListAsync([purchase], cancellationToken);
        var summary = list[0];
        string? offerSummary = null;

        if (purchase.ServiceOfferId is > 0)
        {
            var offer = await _db.Set<ServiceOffer>().AsNoTracking()
                .FirstOrDefaultAsync(o => o.Id == purchase.ServiceOfferId, cancellationToken);
            if (offer is not null)
            {
                offerSummary = offer.DiscountType == ServiceDiscountType.Percentage
                    ? $"{offer.DiscountValue:0.##}% off"
                    : $"AED {offer.DiscountValue:0.##} off";
            }
        }

        return new AdminServicePurchaseDetailDto
        {
            Id = summary.Id,
            ServiceSubscriptionId = summary.ServiceSubscriptionId,
            ServiceTitle = summary.ServiceTitle,
            ServiceTitleAr = summary.ServiceTitleAr,
            CustomerName = summary.CustomerName,
            Email = summary.Email,
            Phone = summary.Phone,
            TotalAmount = summary.TotalAmount,
            AmountPaid = summary.AmountPaid,
            AmountRequested = summary.AmountRequested,
            DiscountAmount = summary.DiscountAmount,
            VatAmount = summary.VatAmount,
            PaymentStatus = summary.PaymentStatus,
            ServiceStatus = summary.ServiceStatus,
            PurchaseDate = summary.PurchaseDate,
            ServiceOfferId = purchase.ServiceOfferId,
            PaymentIntentId = purchase.PaymentIntentId,
            SessionId = purchase.SessionId,
            GatewayReference = purchase.GatewayReference,
            PaymentUnconfirmedSince = purchase.PaymentStatus == PaymentStatuses.Pending ? purchase.PaymentCheckAlertAt : null,
            OfferSummary = offerSummary,
            IsGuest = string.IsNullOrEmpty(purchase.ApplicationUserId)
        };
    }

    public async Task<byte[]> ExportCsvAsync(
        AdminServicePurchaseQuery query,
        CancellationToken cancellationToken = default)
    {
        var purchases = await BuildQuery(query)
            .Include(p => p.ServiceSubscription)
            .OrderByDescending(p => p.Id)
            .ToListAsync(cancellationToken);

        var rows = await MapListAsync(purchases, cancellationToken);

        return CsvText.File(
            "Purchase ID,Service Title,Customer Name,Email,Phone,Purchase Date,Total Without VAT,VAT Amount,Total Inc VAT,Discount Amount,Amount Paid,Remaining Amount,Payment Status,Service Status",
            rows.Select(row => CsvText.Row(
                row.Id,
                row.ServiceTitle,
                row.CustomerName,
                row.Email ?? string.Empty,
                row.Phone ?? string.Empty,
                row.PurchaseDate,
                row.TotalAmount - row.VatAmount,
                row.VatAmount,
                row.TotalAmount,
                row.DiscountAmount,
                row.AmountPaid,
                IsClosed(row) ? 0m : row.TotalAmount - row.AmountPaid,
                row.PaymentStatus,
                row.ServiceStatus)));
    }

    public async Task<AdminServicePurchaseStatisticsDto> GetStatisticsAsync(CancellationToken cancellationToken = default)
    {
        var counts = await _db.ServicePurchases.AsNoTracking()
            .GroupBy(p => p.PaymentStatus)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);
        int Count(string status) =>
            counts.Where(c => string.Equals(c.Status, status, StringComparison.OrdinalIgnoreCase)).Sum(c => c.Count);

        return new AdminServicePurchaseStatisticsDto
        {
            All = counts.Sum(c => c.Count),
            Pending = Count(PaymentStatuses.Pending),
            Approved = Count(ServicePayments.Approved),
            Rejected = Count(PaymentStatuses.Rejected)
        };
    }

    public async Task<AdminServicePurchaseActionResponse> UpdateAsync(
        int id,
        UpdateAdminServicePurchaseRequest request,
        CancellationToken cancellationToken = default)
    {
        var purchase = await _db.ServicePurchases.FirstOrDefaultAsync(p => p.Id == id, cancellationToken)
            ?? throw new InvalidOperationException("Service purchase not found.");

        if (request.AmountPaid is < 0)
            throw new InvalidOperationException("Amount paid cannot be negative.");
        if (request.AmountPaid is > 0 && request.AmountPaid > purchase.TotalAmount)
            throw new InvalidOperationException("Amount paid cannot exceed total amount.");

        purchase.PaymentStatus = Choose(
            request.PaymentStatus, purchase.PaymentStatus, PaymentChoices, "Choose a payment status from the list.");
        purchase.Status = Choose(
            request.ServiceStatus, purchase.Status, ServiceChoices, "Choose a service status from the list.");
        // Before that it holds the amount to ask for, and a payment that arrives is checked against it.
        if (request.AmountPaid is { } paid && ServicePayments.IsPaid(purchase.PaymentStatus))
            purchase.AmountPaid = Prices.Round(paid);

        await _db.SaveChangesAsync(cancellationToken);
        await UpdatePromoUseAsync(purchase, cancellationToken);

        return new AdminServicePurchaseActionResponse
        {
            PurchaseId = purchase.Id,
            PaymentStatus = purchase.PaymentStatus,
            ServiceStatus = purchase.Status,
            AmountPaid = purchase.PaidAmount(),
            Message = "Service purchase updated."
        };
    }

    /// <summary>
    /// What staff may set. The promo code count, the customer's screens and the reports compare these
    /// words, so a typing mistake would quietly break all three.
    /// </summary>
    private static readonly string[] PaymentChoices =
        [PaymentStatuses.Pending, ServicePayments.Approved, PaymentStatuses.Rejected, PaymentStatuses.Cancelled, PaymentStatuses.Refunded];

    private static readonly string[] ServiceChoices = ["Active", "Expired", "Suspended", "Cancelled"];

    /// <summary>Older purchases may hold another word; it stays until staff choose a new one.</summary>
    private static string Choose(string? wanted, string current, string[] choices, string message)
    {
        var value = wanted?.Trim();
        if (string.IsNullOrEmpty(value) || value == current)
            return current;
        return choices.FirstOrDefault(c => c.Equals(value, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException(message);
    }

    /// <summary>A purchase that staff cancel or refund gives its promo code back; one they approve uses it.</summary>
    private async Task UpdatePromoUseAsync(ServicePurchase purchase, CancellationToken cancellationToken)
    {
        if (purchase.PromoCodeId is not { } promoId)
            return;

        var use = PromoUse.ForService(purchase.Id);
        if (string.Equals(purchase.Status, "Cancelled", StringComparison.OrdinalIgnoreCase)
            || purchase.PaymentStatus is PaymentStatuses.Rejected or PaymentStatuses.Refunded)
        {
            await _promoCodes.ReleaseUsageAsync(use, cancellationToken);
        }
        else if (ServicePayments.IsPaid(purchase.PaymentStatus))
        {
            await _promoCodes.RecordUsageAsync(
                promoId, use, new PromoCustomer(purchase.ApplicationUserId, purchase.GuestEmail), cancellationToken);
        }
    }

    private IQueryable<ServicePurchase> BuildQuery(AdminServicePurchaseQuery query)
    {
        var q = _db.ServicePurchases.AsNoTracking().AsQueryable();

        if (!string.IsNullOrWhiteSpace(query.PaymentStatus))
            q = q.Where(p => p.PaymentStatus == query.PaymentStatus);

        if (!string.IsNullOrWhiteSpace(query.ServiceStatus))
            q = q.Where(p => p.Status == query.ServiceStatus);

        if (query.DateFrom is not null)
            q = q.Where(p => p.PurchaseDate >= query.DateFrom.Value.Date);

        if (query.DateTo is not null)
        {
            var end = query.DateTo.Value.Date.AddDays(1);
            q = q.Where(p => p.PurchaseDate < end);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var term = query.Search.Trim().ToLowerInvariant();
            var matchingUserIds = _db.Users.AsNoTracking()
                .Where(u =>
                    (u.Name != null && u.Name.ToLower().Contains(term))
                    || (u.Email != null && u.Email.ToLower().Contains(term))
                    || (u.PhoneNumber != null && u.PhoneNumber.Contains(term)))
                .Select(u => u.Id);

            q = q.Where(p =>
                p.Id.ToString().Contains(term)
                || (p.ServiceSubscription != null && p.ServiceSubscription.Title.ToLower().Contains(term))
                || (p.ServiceSubscription != null && p.ServiceSubscription.TitleAr != null && p.ServiceSubscription.TitleAr.ToLower().Contains(term))
                || (p.GuestName != null && p.GuestName.ToLower().Contains(term))
                || (p.GuestEmail != null && p.GuestEmail.ToLower().Contains(term))
                || (p.GuestPhone != null && p.GuestPhone.Contains(term))
                || (p.PaymentStatus != null && p.PaymentStatus.ToLower().Contains(term))
                || (p.Status != null && p.Status.ToLower().Contains(term))
                || (p.ApplicationUserId != null && matchingUserIds.Contains(p.ApplicationUserId)));
        }

        return q;
    }

    private async Task<IReadOnlyList<AdminServicePurchaseListItemDto>> MapListAsync(
        IReadOnlyList<ServicePurchase> purchases,
        CancellationToken cancellationToken)
    {
        if (purchases.Count == 0)
            return [];

        var userIds = purchases
            .Where(p => !string.IsNullOrEmpty(p.ApplicationUserId))
            .Select(p => p.ApplicationUserId!)
            .Distinct()
            .ToList();

        var users = userIds.Count == 0
            ? new Dictionary<string, ApplicationUser>()
            : await _db.Users.AsNoTracking()
                .Where(u => userIds.Contains(u.Id))
                .ToDictionaryAsync(u => u.Id, cancellationToken);

        return purchases.Select(p =>
        {
            users.TryGetValue(p.ApplicationUserId ?? string.Empty, out var user);

            return new AdminServicePurchaseListItemDto
            {
                Id = p.Id,
                ServiceSubscriptionId = p.ServiceSubscriptionId,
                ServiceTitle = p.ServiceSubscription?.Title ?? "N/A",
                ServiceTitleAr = p.ServiceSubscription?.TitleAr,
                CustomerName = user?.Name ?? p.GuestName ?? "N/A",
                Email = user?.Email ?? p.GuestEmail,
                Phone = user?.PhoneNumber ?? p.GuestPhone,
                TotalAmount = p.TotalAmount,
                AmountPaid = p.PaidAmount(),
                AmountRequested = p.AmountPaid,
                DiscountAmount = p.DiscountAmount,
                VatAmount = Prices.VatIn(p.TotalAmount),
                PaymentStatus = p.PaymentStatus,
                ServiceStatus = p.Status,
                PurchaseDate = p.PurchaseDate
            };
        }).ToList();
    }

    /// <summary>Nothing more is expected for it.</summary>
    private static bool IsClosed(AdminServicePurchaseListItemDto purchase) =>
        purchase.PaymentStatus is PaymentStatuses.Rejected or PaymentStatuses.Cancelled or PaymentStatuses.Refunded
        || purchase.ServiceStatus == "Cancelled";
}
