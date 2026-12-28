using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Contracts.Cart;
using IdealWeightNutrition.Domain.Constants;
using IdealWeightNutrition.Domain.Promotions;
using IdealWeightNutrition.Infrastructure.Persistence;
using IdealWeightNutrition.Utility;
using Microsoft.EntityFrameworkCore;

namespace IdealWeightNutrition.Infrastructure.Services;

internal sealed class PromoCodeService : IPromoCodeService
{
    private const string LimitReached = "This promo code has reached its usage limit.";
    private const string CustomerLimitReached = "You have already used this promo code the maximum number of times.";

    private readonly AppDbContext _db;
    private readonly IDateTimeProvider _clock;

    public PromoCodeService(AppDbContext db, IDateTimeProvider clock)
    {
        _db = db;
        _clock = clock;
    }

    public async Task<PromoValidationResult> ValidateAndCalculateAsync(
        string code,
        IReadOnlyList<PromoCartLine> lines,
        PromoCustomer customer,
        CancellationToken cancellationToken = default)
    {
        var (promo, refusal) = await FindUsableAsync(
            _db.PromoCodes.Include(p => p.ExcludedProducts).Include(p => p.ExcludedComboOffers),
            code,
            customer,
            cancellationToken);
        if (promo is null)
            return Invalid(refusal!);

        var eligibleSubtotal = lines.Where(l => IsEligible(l, promo)).Sum(l => l.UnitPrice * l.Quantity);
        if (eligibleSubtotal <= 0)
            return Invalid("No items in your cart are eligible for this promo code.");

        if (promo.MinimumOrderAmount is > 0 && eligibleSubtotal < promo.MinimumOrderAmount)
        {
            return Invalid($"Minimum order amount of {promo.MinimumOrderAmount:0.##} AED is required for eligible items.");
        }

        var discount = CalculateDiscount(promo, eligibleSubtotal);
        return discount <= 0
            ? Invalid("This promo code does not apply to your cart.")
            : Valid(promo, discount, PromoShares.Split(
                discount,
                lines.Select(l => IsEligible(l, promo) ? l.UnitPrice * l.Quantity : 0).ToList()));
    }

    public async Task<PromoValidationResult> ValidateForServiceAsync(
        string code,
        PromoServiceLine service,
        PromoCustomer customer,
        CancellationToken cancellationToken = default)
    {
        var (promo, refusal) = await FindUsableAsync(
            _db.PromoCodes.Include(p => p.ExcludedServiceSubscriptions),
            code,
            customer,
            cancellationToken);
        if (promo is null)
            return Invalid(refusal!);

        // An offer of this service that needs this code takes the place of the code's own discount and exclusions.
        decimal? offerPrice = service.PricesWithCode.TryGetValue(promo.Id, out var price) ? price : null;

        if (offerPrice is null
            && (promo.ExcludeAllServices || promo.ExcludedServiceSubscriptions.Any(e => e.ServiceSubscriptionId == service.Id)))
            return Invalid("This promo code does not apply to this service.");

        if (offerPrice is null ? promo.ExcludeDiscountedItems && service.Price < service.ListPrice : offerPrice >= service.Price)
            return Invalid("This promo code does not apply to services that are already on offer.");

        if (promo.MinimumOrderAmount is > 0 && service.Price < promo.MinimumOrderAmount)
            return Invalid($"Minimum amount of AED {promo.MinimumOrderAmount:0.##} is required.");

        var discount = service.Price - offerPrice ?? CalculateDiscount(promo, service.Price);
        return discount <= 0 ? Invalid("This promo code does not apply.") : Valid(promo, discount);
    }

    public async Task EnsureWithinLimitsAsync(
        int promoCodeId,
        PromoCustomer customer,
        CancellationToken cancellationToken = default)
    {
        var promo = await _db.PromoCodes.AsNoTracking().FirstOrDefaultAsync(p => p.Id == promoCodeId, cancellationToken);
        if (promo is not null && (await CheckLimitsAsync(promo, customer, cancellationToken)).Refusal is { } refusal)
            throw new PromoCodeLimitException(refusal);
    }

    public Task ReserveUsageAsync(
        int promoCodeId,
        PromoUse use,
        PromoCustomer customer,
        CancellationToken cancellationToken = default) =>
        InTransactionAsync(() => TakeAsync(promoCodeId, use, customer, mustBeWithinLimits: true, cancellationToken), cancellationToken);

    public Task<bool> RecordUsageAsync(
        int promoCodeId,
        PromoUse use,
        PromoCustomer customer,
        CancellationToken cancellationToken = default) =>
        InTransactionAsync(() => TakeAsync(promoCodeId, use, customer, mustBeWithinLimits: false, cancellationToken), cancellationToken);

    public Task<int> ReleaseUsageAsync(PromoUse use, CancellationToken cancellationToken = default) =>
        InTransactionAsync(
            async () =>
            {
                var promoIds = await UsesOf(use).Select(u => u.PromoCodeId).Distinct().OrderBy(id => id).ToListAsync(cancellationToken);
                var released = 0;
                foreach (var promoId in promoIds)
                {
                    await LockAsync(promoId, cancellationToken);
                    var deleted = await UsesOf(use).Where(u => u.PromoCodeId == promoId).ExecuteDeleteAsync(cancellationToken);
                    await AddToCountAsync(promoId, -deleted, cancellationToken);
                    released += deleted;
                }

                return released;
            },
            cancellationToken);

    /// <summary>
    /// Records one use. The code's own row is locked first, so everyone who wants the last use waits
    /// for the one before. Returns whether the use was within the limits.
    /// </summary>
    private async Task<bool> TakeAsync(
        int promoCodeId,
        PromoUse use,
        PromoCustomer customer,
        bool mustBeWithinLimits,
        CancellationToken cancellationToken)
    {
        await LockAsync(promoCodeId, cancellationToken);

        // An order uses a code once, however many confirmations (return page, webhook, background job) arrive.
        if (await UsesOf(use).AnyAsync(u => u.PromoCodeId == promoCodeId, cancellationToken))
            return true;

        var promo = await _db.PromoCodes.AsNoTracking().FirstOrDefaultAsync(p => p.Id == promoCodeId, cancellationToken);
        if (promo is null)
            return true;

        var (refusal, handOver) = await CheckLimitsAsync(promo, customer, cancellationToken);
        if (refusal is not null && mustBeWithinLimits)
            throw new PromoCodeLimitException(refusal);

        if (handOver.Count > 0)
        {
            var freed = await _db.PromoCodeUsages.Where(u => handOver.Contains(u.Id)).ExecuteDeleteAsync(cancellationToken);
            await AddToCountAsync(promoCodeId, -freed, cancellationToken);
        }

        _db.PromoCodeUsages.Add(new PromoCodeUsage
        {
            PromoCodeId = promoCodeId,
            UserId = customer.UserId,
            Email = Normalize(customer.Email),
            OrderId = use.OrderId,
            ServicePurchaseId = use.ServicePurchaseId,
            UsedDate = _clock.Now
        });
        await _db.SaveChangesAsync(cancellationToken);
        await AddToCountAsync(promoCodeId, 1, cancellationToken);
        return refusal is null;
    }

    private async Task<(PromoCode? Promo, string? Refusal)> FindUsableAsync(
        IQueryable<PromoCode> promos,
        string code,
        PromoCustomer customer,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(code))
            return (null, "Please enter a promo code.");

        var wanted = code.Trim().ToLower();
        var promo = await promos.AsNoTracking().FirstOrDefaultAsync(p => p.Code.ToLower() == wanted, cancellationToken);
        if (promo is null || !promo.IsActive)
            return (null, "Invalid or inactive promo code.");

        var now = _clock.Now;
        if (now < promo.StartDate)
            return (null, "This promo code is not valid yet.");
        if (now > promo.EndDate)
            return (null, "This promo code has expired.");

        var (refusal, _) = await CheckLimitsAsync(promo, customer, cancellationToken);
        return refusal is null ? (promo, null) : (null, refusal);
    }

    /// <summary>
    /// A use that the customer's own unpaid order is holding never blocks them: someone who comes back
    /// from the payment page must be able to try again. <c>HandOver</c> lists the uses to take back
    /// from those orders because no other is left.
    /// </summary>
    private async Task<(string? Refusal, List<int> HandOver)> CheckLimitsAsync(
        PromoCode promo,
        PromoCustomer customer,
        CancellationToken cancellationToken)
    {
        if (promo.UsageLimit is not > 0 && promo.UsageLimitPerUser is not > 0)
            return (null, []);

        var userId = string.IsNullOrEmpty(customer.UserId) ? null : customer.UserId;
        var email = Normalize(customer.Email);
        var accountEmail = userId is null
            ? null
            : Normalize(await _db.Users.Where(u => u.Id == userId).Select(u => u.Email).FirstOrDefaultAsync(cancellationToken));

        // One person can appear as an account and as a guest with the same email.
        var normalizedEmail = email?.ToUpperInvariant();
        var guestOrders = customer.OwnOrderIds ?? [];
        var uses = await _db.PromoCodeUsages.AsNoTracking()
            .Where(u => u.PromoCodeId == promo.Id)
            .Where(u => (userId != null && u.UserId == userId)
                || (email != null && u.Email == email)
                || (accountEmail != null && u.Email == accountEmail)
                || (u.OrderId != null && guestOrders.Contains(u.OrderId.Value))
                || (normalizedEmail != null && _db.Users.Any(x => x.Id == u.UserId && x.NormalizedEmail == normalizedEmail)))
            .Select(u => new { u.Id, u.OrderId, u.ServicePurchaseId })
            .ToListAsync(cancellationToken);
        if (uses.Count == 0)
            return (promo.UsageLimit is > 0 && promo.TimesUsed >= promo.UsageLimit ? LimitReached : null, []);

        var orderIds = uses.Where(u => u.OrderId != null).Select(u => u.OrderId!.Value).ToList();
        var purchaseIds = uses.Where(u => u.ServicePurchaseId != null).Select(u => u.ServicePurchaseId!.Value).ToList();
        var provenEmail = customer.EmailVerified ? email : null;

        var unpaidOrders = orderIds.Count == 0
            ? []
            : await _db.OrderHeaders.AsNoTracking()
                .Where(o => orderIds.Contains(o.Id)
                    && ((userId != null && o.ApplicationUserId == userId) || guestOrders.Contains(o.Id))
                    && o.OrderStatus == OrderStatuses.Pending
                    && o.PaymentStatus == PaymentStatuses.Pending
                    && (o.PaymentMethod == PaymentMethods.Geidea
                        || o.PaymentMethod == PaymentMethods.Tamara
                        || o.PaymentMethod == PaymentMethods.Tabby))
                .Select(o => o.Id)
                .ToListAsync(cancellationToken);
        var unpaidPurchases = purchaseIds.Count == 0
            ? []
            : await _db.ServicePurchases.AsNoTracking()
                .Where(p => purchaseIds.Contains(p.Id)
                    && ((userId != null && p.ApplicationUserId == userId) || (provenEmail != null && p.GuestEmail == provenEmail))
                    && p.PaymentStatus == PaymentStatuses.Pending)
                .Select(p => p.Id)
                .ToListAsync(cancellationToken);

        var held = uses
            .Where(u => (u.OrderId != null && unpaidOrders.Contains(u.OrderId.Value))
                || (u.ServicePurchaseId != null && unpaidPurchases.Contains(u.ServicePurchaseId.Value)))
            .Select(u => u.Id)
            .ToList();

        var refusal =
            promo.UsageLimit is > 0 && promo.TimesUsed - held.Count >= promo.UsageLimit ? LimitReached
            : promo.UsageLimitPerUser is > 0 && uses.Count - held.Count >= promo.UsageLimitPerUser ? CustomerLimitReached
            : null;
        var noneLeft = (promo.UsageLimit is > 0 && promo.TimesUsed >= promo.UsageLimit)
            || (promo.UsageLimitPerUser is > 0 && uses.Count >= promo.UsageLimitPerUser);
        return (refusal, noneLeft ? held : []);
    }

    private IQueryable<PromoCodeUsage> UsesOf(PromoUse use) =>
        use.OrderId is { } orderId
            ? _db.PromoCodeUsages.Where(u => u.OrderId == orderId)
            : _db.PromoCodeUsages.Where(u => u.ServicePurchaseId == use.ServicePurchaseId);

    private Task LockAsync(int promoCodeId, CancellationToken cancellationToken) =>
        AddToCountAsync(promoCodeId, 0, cancellationToken);

    private Task AddToCountAsync(int promoCodeId, int uses, CancellationToken cancellationToken) =>
        _db.PromoCodes
            .Where(p => p.Id == promoCodeId)
            .ExecuteUpdateAsync(
                s => s.SetProperty(p => p.TimesUsed, p => p.TimesUsed + uses > 0 ? p.TimesUsed + uses : 0),
                cancellationToken);

    private async Task<T> InTransactionAsync<T>(Func<Task<T>> work, CancellationToken cancellationToken)
    {
        if (_db.Database.CurrentTransaction is not null)
            return await work();

        await using var transaction = await _db.Database.BeginTransactionAsync(cancellationToken);
        var result = await work();
        await transaction.CommitAsync(cancellationToken);
        return result;
    }

    private static string? Normalize(string? email) =>
        string.IsNullOrWhiteSpace(email) ? null : email.Trim().ToLowerInvariant();

    private static PromoValidationResult Invalid(string message) =>
        new() { IsValid = false, Message = message };

    private static PromoValidationResult Valid(
        PromoCode promo,
        decimal discount,
        IReadOnlyList<decimal>? lineDiscounts = null) =>
        new()
        {
            IsValid = true,
            Message = "Promo code applied.",
            DiscountAmount = discount,
            LineDiscounts = lineDiscounts ?? [],
            Promo = new CartPromoDto
            {
                Id = promo.Id,
                Code = promo.Code,
                Description = promo.Description,
                DiscountAmount = discount
            }
        };

    /// <summary>Never more than the amount it is taken from.</summary>
    private static decimal CalculateDiscount(PromoCode promo, decimal amount)
    {
        var discount = promo.DiscountType == DiscountType.Percentage
            ? amount * promo.DiscountValue / 100m
            : promo.DiscountValue;
        if (promo.MaximumDiscountAmount is > 0)
            discount = Math.Min(discount, promo.MaximumDiscountAmount.Value);

        return Math.Min(Prices.Round(discount), amount);
    }

    private static bool IsEligible(PromoCartLine line, PromoCode promo)
    {
        if (promo.ExcludedProducts.Any(e => e.ProductId == line.ProductId))
            return false;

        if (line.ComboOfferId is > 0 && promo.ExcludedComboOffers.Any(e => e.ComboOfferId == line.ComboOfferId))
            return false;

        if (promo.ExcludeDiscountedItems)
        {
            if (line.FlashSaleItemId is > 0 || line.ComboOfferId is > 0)
                return false;

            if (line.ListPrice > line.UnitPrice || line.ProductListPrice > line.UnitPrice)
                return false;
        }

        return true;
    }
}
