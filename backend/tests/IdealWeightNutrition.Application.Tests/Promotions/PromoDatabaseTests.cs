using IdealWeightNutrition.Api;
using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Application.Tests.Orders;
using IdealWeightNutrition.Application.Tests.Payments;
using IdealWeightNutrition.Contracts.Admin;
using IdealWeightNutrition.Contracts.Cart;
using IdealWeightNutrition.Contracts.Services;
using IdealWeightNutrition.Domain.Catalogue;
using IdealWeightNutrition.Domain.Checkout;
using IdealWeightNutrition.Domain.Constants;
using IdealWeightNutrition.Domain.Identity;
using IdealWeightNutrition.Domain.Promotions;
using IdealWeightNutrition.Domain.Services;
using IdealWeightNutrition.Infrastructure.Persistence;
using IdealWeightNutrition.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using MsOptions = Microsoft.Extensions.Options.Options;

namespace IdealWeightNutrition.Application.Tests.Promotions;

/// <summary>CUS-02, CUS-03, PAY-07 to PAY-09, PAY-19, PAY-20, ADM-05.</summary>
[Trait("Category", "Database")]
public sealed class PromoDatabaseTests : IClassFixture<LocalDbFixture>
{
    private static readonly DateTime Now = new(2026, 12, 24, 12, 0, 0);

    private readonly LocalDbFixture _fixture;
    private readonly IDistributedCache _cache = new MemoryDistributedCache(MsOptions.Create(new MemoryDistributedCacheOptions()));
    private readonly Clock _clock = new();

    public PromoDatabaseTests(LocalDbFixture fixture) => _fixture = fixture;

    // ---- PAY-08: limits count guests

    [Fact]
    public async Task A_guest_uses_up_the_code_by_email_as_guest_and_as_account()
    {
        var promo = await PromoAsync(perUser: 1);
        var email = $"{Tag()}@example.test";
        var user = await UserAsync(email);
        await ReserveAsync(promo, await OrderAsync(email, cod: true), new PromoCustomer(null, email.ToUpperInvariant()));

        await using var db = _fixture.CreateContext();
        var promos = Promos(db);
        await Assert.ThrowsAsync<PromoCodeLimitException>(() => promos.EnsureWithinLimitsAsync(promo, new PromoCustomer(null, email)));
        await Assert.ThrowsAsync<PromoCodeLimitException>(() => promos.EnsureWithinLimitsAsync(promo, new PromoCustomer(user)));
        await promos.EnsureWithinLimitsAsync(promo, new PromoCustomer(null, "someone-else@example.test"));
        Assert.Equal(1, await TimesUsedAsync(promo));
    }

    [Fact]
    public async Task An_account_cannot_use_the_code_again_as_a_guest()
    {
        var promo = await PromoAsync(perUser: 1);
        var email = $"{Tag()}@example.test";
        var user = await UserAsync(email);
        await using var db = _fixture.CreateContext();
        // A use recorded before emails were kept.
        db.PromoCodeUsages.Add(new PromoCodeUsage { PromoCodeId = promo, UserId = user, OrderId = await OrderAsync(email, cod: true), UsedDate = Now });
        await db.SaveChangesAsync();

        await Assert.ThrowsAsync<PromoCodeLimitException>(() => Promos(db).EnsureWithinLimitsAsync(promo, new PromoCustomer(null, email)));
    }

    // ---- PAY-19: the use is held when the order is placed

    [Fact]
    public async Task Only_one_of_several_orders_gets_the_last_use()
    {
        var promo = await PromoAsync(limit: 1);
        var orders = new List<int>();
        for (var i = 0; i < 6; i++)
            orders.Add(await OrderAsync($"guest{i}@example.test"));

        var results = await Task.WhenAll(orders.Select((order, i) => Task.Run(async () =>
        {
            try
            {
                await ReserveAsync(promo, order, new PromoCustomer(null, $"guest{i}@example.test"));
                return true;
            }
            catch (PromoCodeLimitException)
            {
                return false;
            }
        })));

        Assert.Single(results, ok => ok);
        Assert.Equal(1, await TimesUsedAsync(promo));
    }

    [Fact]
    public async Task Trying_again_takes_the_use_over_and_a_late_second_payment_is_reported()
    {
        var promo = await PromoAsync(limit: 1, perUser: 1);
        var email = $"{Tag()}@example.test";
        var user = await UserAsync(email);
        var first = await OrderAsync(email, user);
        var second = await OrderAsync(email, user);
        await ReserveAsync(promo, first, new PromoCustomer(user, email));

        await ReserveAsync(promo, second, new PromoCustomer(user, email));

        Assert.Equal(1, await TimesUsedAsync(promo));
        Assert.Equal([second], await OrdersWithUseAsync(promo));

        // Both payment pages were still open and both are paid.
        Assert.True(await PayAsync(promo, second, user, email));
        Assert.False(await PayAsync(promo, first, user, email));
        Assert.Equal(2, await TimesUsedAsync(promo));
    }

    [Fact]
    public async Task A_code_with_uses_left_stays_on_the_earlier_order()
    {
        var promo = await PromoAsync(limit: 5, perUser: 2);
        var user = await UserAsync($"{Tag()}@example.test");
        var first = await OrderAsync("a@example.test", user);
        var second = await OrderAsync("a@example.test", user);
        await ReserveAsync(promo, first, new PromoCustomer(user));
        await ReserveAsync(promo, second, new PromoCustomer(user));
        Assert.Equal([first, second], await OrdersWithUseAsync(promo));
    }

    [Fact]
    public async Task Nobody_can_take_a_use_from_an_order_by_typing_its_email()
    {
        var promo = await PromoAsync(perUser: 1);
        var first = await OrderAsync("victim@example.test");
        await ReserveAsync(promo, first, new PromoCustomer(null, "victim@example.test"));
        var second = await OrderAsync("victim@example.test");

        await Assert.ThrowsAsync<PromoCodeLimitException>(
            () => ReserveAsync(promo, second, new PromoCustomer(null, "victim@example.test")));
        // The same cart may try again.
        await ReserveAsync(promo, second, new PromoCustomer(null, "victim@example.test", OwnOrderIds: [first]));
        Assert.Equal([second], await OrdersWithUseAsync(promo));
    }

    [Fact]
    public async Task A_use_is_recorded_once_and_given_back_once()
    {
        var promo = await PromoAsync(limit: 5);
        var order = await OrderAsync("a@example.test");
        var use = PromoUse.ForOrder(order);
        await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => Task.Run(() => ReserveAsync(promo, order, new PromoCustomer(null, "a@example.test")))));
        Assert.Equal(1, await TimesUsedAsync(promo));

        var released = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => Task.Run(async () =>
        {
            await using var db = _fixture.CreateContext();
            return await Promos(db).ReleaseUsageAsync(use);
        })));
        Assert.Equal(1, released.Sum());
        Assert.Equal(0, await TimesUsedAsync(promo));
    }

    // ---- PAY-09: services follow the same rules

    [Fact]
    public async Task A_code_that_excludes_services_does_not_work_on_them()
    {
        var service = await ServiceAsync(200);
        var closed = await PromoAsync(noServices: true);
        var open = await PromoAsync();

        var refused = await QuoteAsync(service, closed);
        Assert.Equal((200m, null, "This promo code does not apply to this service."),
            (refused.TotalAmount, refused.AppliedPromoCode, refused.PromoMessage));
        Assert.Equal(180, (await QuoteAsync(service, open)).TotalAmount);
    }

    [Fact]
    public async Task Orders_and_services_share_the_limits_of_a_code()
    {
        var service = await ServiceAsync(200);
        var promo = await PromoAsync(perUser: 1);
        var user = await UserAsync($"{Tag()}@example.test");
        Assert.Equal(180, (await QuoteAsync(service, promo, user)).TotalAmount);

        await ReserveAsync(promo, await OrderAsync("a@example.test", user, cod: true), new PromoCustomer(user));

        var quote = await QuoteAsync(service, promo, user);
        Assert.Equal(200, quote.TotalAmount);
        Assert.Equal("You have already used this promo code the maximum number of times.", quote.PromoMessage);
    }

    [Fact]
    public async Task A_use_on_a_service_is_listed_and_given_back_when_staff_cancel_it()
    {
        var promo = await PromoAsync(limit: 1);
        int purchaseId;
        await using (var db = _fixture.CreateContext())
        {
            var purchase = new ServicePurchase
            {
                ServiceSubscriptionId = await ServiceAsync(200), GuestEmail = "g@example.test", TotalAmount = 180, AmountPaid = 180,
                DiscountAmount = 20, PromoCodeId = promo, PurchaseDate = Now
            };
            db.ServicePurchases.Add(purchase);
            await db.SaveChangesAsync();
            purchaseId = purchase.Id;
            await Promos(db).ReserveUsageAsync(promo, PromoUse.ForService(purchaseId), new PromoCustomer(null, "g@example.test"));
        }

        await using (var db = _fixture.CreateContext())
        {
            var usage = Assert.Single(await new AdminPromoCodeService(db, _clock).GetUsagesAsync(promo));
            Assert.Equal((null, purchaseId, "g@example.test", 20m), (usage.OrderId, usage.ServicePurchaseId, usage.UserEmail, usage.DiscountAmount));

            // With an offer as well, the stored discount is not the code's alone.
            var offer = new ServiceOffer { ServiceSubscriptionId = await ServiceAsync(200), DiscountType = ServiceDiscountType.Percentage, DiscountValue = 50 };
            db.Add(offer);
            await db.SaveChangesAsync();
            await db.ServicePurchases.Where(p => p.Id == purchaseId).ExecuteUpdateAsync(s => s.SetProperty(p => p.ServiceOfferId, offer.Id));
            Assert.Null((await new AdminPromoCodeService(db, _clock).GetUsagesAsync(promo)).Single().DiscountAmount);

            await new AdminServicePurchaseService(db, Promos(db)).UpdateAsync(purchaseId, new UpdateAdminServicePurchaseRequest { PaymentStatus = "Rejected" });
        }

        Assert.Equal(0, await TimesUsedAsync(promo));
    }

    // ---- CUS-03

    [Fact]
    public async Task The_best_service_offer_is_applied_without_being_asked_for()
    {
        var service = await ServiceAsync(400, (ServiceDiscountType.FixedAmount, 60), (ServiceDiscountType.Percentage, 50));
        var quote = await QuoteAsync(service, null);
        Assert.Equal((200m, 200m, 200m), (quote.TotalAmount, quote.DiscountAmount, quote.AmountToPay));
        Assert.NotNull(quote.AppliedOfferId);
    }

    // ---- PAY-26: an offer that needs a code

    [Fact]
    public async Task An_offer_with_a_code_is_only_for_customers_who_enter_it()
    {
        var service = await ServiceAsync(200);
        // Codes for products usually exclude services. The offer names this one, so it counts.
        var promo = await PromoAsync(noServices: true);
        var other = await PromoAsync();
        var offer = await OfferWithCodeAsync(service, promo, percent: 30);

        var plain = await QuoteAsync(service, null);
        Assert.Equal((200m, null, null), (plain.TotalAmount, plain.AppliedOfferId, plain.AppliedPromoCode));
        Assert.Equal((180m, null), ((await QuoteAsync(service, other)).TotalAmount, (await QuoteAsync(service, other)).AppliedOfferId));

        // The offer's 30% takes the place of the code's own 10%.
        var with = await QuoteAsync(service, promo);
        Assert.Equal((140m, 60m, offer), (with.TotalAmount, with.DiscountAmount, with.AppliedOfferId));
        Assert.NotNull(with.AppliedPromoCode);

        await using var db = _fixture.CreateContext();
        var shown = (await new ServiceSubscriptionService(db, _clock).GetActiveAsync(service))!;
        Assert.Equal((null, false, 0), (shown.SalePrice, shown.HasActiveOffer, shown.ActiveOffers.Count));
    }

    [Fact]
    public async Task An_offer_for_everyone_is_never_made_worse_by_a_code()
    {
        var service = await ServiceAsync(200, (ServiceDiscountType.Percentage, 40));
        var promo = await PromoAsync();
        await OfferWithCodeAsync(service, promo, percent: 30);

        var quote = await QuoteAsync(service, promo);

        Assert.Equal((120m, null, "This promo code does not apply to services that are already on offer."),
            (quote.TotalAmount, quote.AppliedPromoCode, quote.PromoMessage));

        await OfferWithCodeAsync(service, promo, percent: 50);
        Assert.Equal(100m, (await QuoteAsync(service, promo)).TotalAmount);
    }

    [Fact]
    public async Task A_code_that_is_used_up_does_not_open_its_offer()
    {
        var service = await ServiceAsync(200);
        var promo = await PromoAsync(limit: 1);
        await OfferWithCodeAsync(service, promo, percent: 30);
        await ReserveAsync(promo, await OrderAsync("someone@example.test", cod: true), new PromoCustomer(null, "someone@example.test"));

        var quote = await QuoteAsync(service, promo);

        Assert.Equal((200m, null, null), (quote.TotalAmount, quote.AppliedOfferId, quote.AppliedPromoCode));
        Assert.NotNull(quote.PromoMessage);
    }

    // ---- CUS-02 and PAY-20: the cart follows the running flash sale

    [Fact]
    public async Task A_product_in_a_flash_sale_gets_that_price_wherever_it_is_added()
    {
        var product = await ProductAsync(100);
        var item = await FlashAsync(product, 60, left: 5);
        await using var db = _fixture.CreateContext();
        var cart = Cart(db);
        var guest = cart.CreateGuestCartId();

        var line = Assert.Single((await cart.AddItemAsync(null, guest, new AddCartItemRequest { ProductId = product, Quantity = 2 })).Items);

        Assert.Equal((60m, 120m, item, 5, null), (line.UnitPrice, line.LineTotal, line.FlashSaleItemId, line.MaxQuantity, line.PreviousUnitPrice));
        // Coming from the sale page adds to the same line.
        var again = await cart.AddItemAsync(null, guest, new AddCartItemRequest { ProductId = product, FlashSaleItemId = item });
        Assert.Equal(3, Assert.Single(again.Items).Quantity);
        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => cart.AddItemAsync(null, guest, new AddCartItemRequest { ProductId = product, Quantity = 3 }));
        Assert.Equal("Only 5 item(s) available for this flash sale.", error.Message);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task When_the_sale_ends_the_cart_shows_the_normal_price_and_what_it_was(bool signedIn)
    {
        var product = await ProductAsync(100);
        await FlashAsync(product, 60, left: 5);
        await using var db = _fixture.CreateContext();
        var cart = Cart(db);
        var user = signedIn ? await UserAsync($"{Tag()}@example.test") : null;
        var guest = signedIn ? null : cart.CreateGuestCartId();
        await cart.AddItemAsync(user, guest, new AddCartItemRequest { ProductId = product, Quantity = 2 });

        await SetFlashAsync(product, price: 45);
        Assert.Equal((45m, null), Price(await cart.GetCartAsync(user, guest)));
        await SetFlashAsync(product, price: 50);
        Assert.Equal((50m, 45m), Price(await cart.GetCartAsync(user, guest)));

        _clock.Now = Now.AddDays(3);
        var ended = await cart.GetCartAsync(user, guest);
        Assert.Equal((100m, 45m), Price(ended));
        Assert.Equal((200m, (int?)null), (ended.Total, ended.Items[0].FlashSaleItemId));

        // Once the customer changes the line they have seen the price.
        var changed = await cart.UpdateItemAsync(user, guest, ended.Items[0].LineId, new UpdateCartItemRequest { Quantity = 1 });
        Assert.Equal((100m, null), Price(changed));

        static (decimal, decimal?) Price(CartResponse response) => (response.Items.Single().UnitPrice, response.Items.Single().PreviousUnitPrice);
    }

    [Fact]
    public async Task A_line_with_more_than_the_sale_has_left_keeps_the_normal_price()
    {
        var product = await ProductAsync(100);
        await using var db = _fixture.CreateContext();
        var cart = Cart(db);
        var guest = cart.CreateGuestCartId();
        await cart.AddItemAsync(null, guest, new AddCartItemRequest { ProductId = product, Quantity = 4 });
        await FlashAsync(product, 60, left: 2);

        var line = (await cart.GetCartAsync(null, guest)).Items.Single();
        Assert.Equal((100m, true, 20), (line.UnitPrice, line.InStock, line.MaxQuantity));
        await cart.UpdateItemAsync(null, guest, line.LineId, new UpdateCartItemRequest { Quantity = 3 });
        var two = await cart.UpdateItemAsync(null, guest, line.LineId, new UpdateCartItemRequest { Quantity = 2 });
        Assert.Equal(120, two.Total);
    }

    [Fact]
    public async Task A_sale_item_for_one_variant_does_not_change_the_others()
    {
        var prices = await FlashPrices.LoadAsync(_fixture.CreateContext(), [], Now, () => Task.FromResult(new Dictionary<StockKey, int>()), default);
        Assert.Null(prices.Best(1, null, 100));

        var product = await ProductAsync(100, variants: [100, 100]);
        await using var db = _fixture.CreateContext();
        var variants = await db.Set<ProductVariant>().Where(v => v.ProductId == product).OrderBy(v => v.Id).Select(v => v.Id).ToListAsync();
        await FlashAsync(product, 70, left: 5, variant: variants[0]);
        var cart = Cart(db);
        var guest = cart.CreateGuestCartId();

        await cart.AddItemAsync(null, guest, new AddCartItemRequest { ProductId = product, ProductVariantId = variants[0] });
        var both = await cart.AddItemAsync(null, guest, new AddCartItemRequest { ProductId = product, ProductVariantId = variants[1] });

        Assert.Equal([70m, 100m], both.Items.Select(i => i.UnitPrice));
    }

    // ---- PAY-07: the discount comes from what is really paid

    [Fact]
    public async Task An_ended_combo_no_longer_adds_to_the_discount()
    {
        var product = await ProductAsync(179);
        var other = await ProductAsync(500);
        var promo = await PromoAsync(percent: 30);
        int combo;
        await using (var seed = _fixture.CreateContext())
        {
            var offer = new ComboOffer
            {
                Name = Tag(), ComboPrice = 600, IsActive = true, StartDate = Now.AddDays(-1), EndDate = Now.AddDays(1),
                Items = [new ComboOfferItem { ProductId = other, Quantity = 1 }]
            };
            seed.ComboOffers.Add(offer);
            await seed.SaveChangesAsync();
            combo = offer.Id;
        }

        await using var db = _fixture.CreateContext();
        var cart = Cart(db);
        var guest = cart.CreateGuestCartId();
        await cart.AddItemAsync(null, guest, new AddCartItemRequest { ProductId = product });
        var full = await cart.AddItemAsync(null, guest, new AddCartItemRequest { ComboOfferId = combo });
        Assert.Equal([179m, 600m], full.Items.Select(i => i.LineTotal));
        var code = await db.PromoCodes.Where(p => p.Id == promo).Select(p => p.Code).SingleAsync();
        Assert.Equal(233.7m, (await cart.ApplyPromoAsync(null, guest, new ApplyPromoRequest { Code = code })).Discount);

        _clock.Now = Now.AddDays(2);
        var ended = await cart.GetCartAsync(null, guest);

        Assert.Equal((179m, 53.7m, 125.3m), (ended.Subtotal, ended.Discount, ended.Total));
    }

    // ---- ADM-05 and the script

    [Fact]
    public async Task Staff_can_save_a_one_day_code_and_it_works_that_whole_day()
    {
        await using var db = _fixture.CreateContext();
        var admin = new AdminPromoCodeService(db, _clock);
        var saved = await admin.CreateAsync(
            new UpsertAdminPromoCodeRequest
            {
                Code = Tag(), Description = "x", DiscountType = PromoDiscountType.Percentage, DiscountValue = 10,
                StartDate = Now.Date, EndDate = Now.Date, IsActive = true
            },
            null);
        PromoCartLine[] lines = [new() { ProductId = 1, UnitPrice = 100, Quantity = 1, ListPrice = 100, ProductListPrice = 100 }];

        foreach (var (time, valid) in new[] { (Now, true), (Now.Date.AddHours(23.9), true), (Now.Date.AddDays(1), false) })
        {
            _clock.Now = time;
            Assert.Equal(valid, (await Promos(db).ValidateAndCalculateAsync(saved.Code, lines, new PromoCustomer(null))).IsValid);
        }
    }

    [Fact]
    public async Task The_script_adds_the_columns_and_moves_only_offers_that_still_run()
    {
        var fixture = new LocalDbFixture();
        await fixture.InitializeAsync();
        try
        {
            await using var db = fixture.CreateContext();
            var uaeToday = DateTime.UtcNow.AddHours(4).Date;
            DateTime[] ends = [uaeToday.AddDays(-1), uaeToday, uaeToday.AddDays(9), uaeToday.AddDays(9).AddHours(18)];
            db.PromoCodes.AddRange(ends.Select((end, i) => new PromoCode { Code = $"P{i}", Description = "", EndDate = end }));
            db.ComboOffers.Add(new ComboOffer { Name = "c", EndDate = uaeToday });
            await db.SaveChangesAsync();
            await db.Database.ExecuteSqlRawAsync("""
                ALTER TABLE PromoCodeUsages DROP COLUMN Email, ServicePurchaseId;
                ALTER TABLE PromoCodeUsages ALTER COLUMN OrderId int NOT NULL;
                CREATE INDEX IX_PromoCodeUsages_OrderId ON PromoCodeUsages (OrderId);
                ALTER TABLE ServicePurchases DROP COLUMN PromoCodeId, PromoCodeText;
                """);
            const string script = "backend/sql/2026-12-promo-usage.sql";
            Assert.Contains(script, await DatabaseInitializer.FindMissingScriptsAsync(db, default));

            await DatabaseInitializer.EnsurePromoUsageAsync(db, NullLogger.Instance);
            await DatabaseInitializer.EnsurePromoUsageAsync(db, NullLogger.Instance);

            Assert.DoesNotContain(script, await DatabaseInitializer.FindMissingScriptsAsync(db, default));
            Assert.Equal(
                [ends[0], ends[1].AddSeconds(86399), ends[2].AddSeconds(86399), ends[3]],
                await db.PromoCodes.AsNoTracking().OrderBy(p => p.Id).Select(p => p.EndDate).ToListAsync());
            Assert.Equal(uaeToday.AddSeconds(86399), await db.ComboOffers.AsNoTracking().Select(c => c.EndDate).SingleAsync());
            db.PromoCodeUsages.Add(new PromoCodeUsage { PromoCodeId = 1, Email = "g@example.test", UsedDate = Now });
            await db.SaveChangesAsync();
        }
        finally
        {
            await fixture.DisposeAsync();
        }
    }

    // ---- helpers

    private static string Tag() => Guid.NewGuid().ToString("N")[..8];

    private PromoCodeService Promos(AppDbContext db) => new(db, _clock);

    private CartService Cart(AppDbContext db) => TestCarts.Create(db, _cache, _clock);

    private async Task ReserveAsync(int promo, int order, PromoCustomer customer)
    {
        await using var db = _fixture.CreateContext();
        await Promos(db).ReserveUsageAsync(promo, PromoUse.ForOrder(order), customer);
    }

    private async Task<bool> PayAsync(int promo, int order, string user, string email)
    {
        await using var db = _fixture.CreateContext();
        await db.OrderHeaders.Where(o => o.Id == order).ExecuteUpdateAsync(s => s
            .SetProperty(o => o.PaymentStatus, PaymentStatuses.Paid).SetProperty(o => o.OrderStatus, OrderStatuses.Paid));
        return await Promos(db).RecordUsageAsync(promo, PromoUse.ForOrder(order), new PromoCustomer(user, email));
    }

    private async Task<int> TimesUsedAsync(int promo)
    {
        await using var db = _fixture.CreateContext();
        var uses = await db.PromoCodeUsages.CountAsync(u => u.PromoCodeId == promo);
        var counted = await db.PromoCodes.Where(p => p.Id == promo).Select(p => p.TimesUsed).SingleAsync();
        Assert.Equal(uses, counted);
        return counted;
    }

    private async Task<List<int>> OrdersWithUseAsync(int promo)
    {
        await using var db = _fixture.CreateContext();
        return await db.PromoCodeUsages.Where(u => u.PromoCodeId == promo).Select(u => u.OrderId!.Value).OrderBy(id => id).ToListAsync();
    }

    private async Task<ServiceCheckoutQuoteResponse> QuoteAsync(int service, int? promo, string? user = null)
    {
        await using var db = _fixture.CreateContext();
        var code = await db.PromoCodes.Where(p => p.Id == promo).Select(p => p.Code).SingleOrDefaultAsync();
        return await new ServiceCheckoutService(db, null!, null!, null!, null!, null!, null!, Promos(db), null!, _clock, NullLogger<ServiceCheckoutService>.Instance)
            .GetQuoteAsync(user, new ServiceCheckoutQuoteRequest { ServiceId = service, PromoCode = code });
    }

    private async Task<int> PromoAsync(int? limit = null, int? perUser = null, bool noServices = false, decimal percent = 10)
    {
        await using var db = _fixture.CreateContext();
        var promo = new PromoCode
        {
            Code = Tag(), Description = "", DiscountType = DiscountType.Percentage, DiscountValue = percent, IsActive = true,
            StartDate = Now.AddDays(-9), EndDate = Now.AddDays(9), UsageLimit = limit, UsageLimitPerUser = perUser, ExcludeAllServices = noServices
        };
        db.PromoCodes.Add(promo);
        await db.SaveChangesAsync();
        return promo.Id;
    }

    private async Task<string> UserAsync(string email)
    {
        await using var db = _fixture.CreateContext();
        var id = Tag();
        db.Users.Add(new ApplicationUser { Id = id, UserName = id, Email = email, NormalizedEmail = email.ToUpperInvariant() });
        await db.SaveChangesAsync();
        return id;
    }

    private async Task<int> OrderAsync(string email, string? user = null, bool cod = false)
    {
        await using var db = _fixture.CreateContext();
        var order = new OrderHeader
        {
            ApplicationUserId = user, Email = email, Name = "x", PhoneNumber = "0", StreetAddress = "", City = "Dubai", OrderDate = Now,
            PaymentMethod = cod ? PaymentMethods.Cod : PaymentMethods.Geidea, PaymentStatus = PaymentStatuses.Pending, OrderStatus = OrderStatuses.Pending
        };
        db.OrderHeaders.Add(order);
        await db.SaveChangesAsync();
        return order.Id;
    }

    private async Task<int> ServiceAsync(decimal price, params (ServiceDiscountType Type, decimal Value)[] offers)
    {
        await using var db = _fixture.CreateContext();
        var service = new ServiceSubscription
        {
            Title = Tag(), Price = price, IsActive = true,
            Offers = offers.Select(o => new ServiceOffer
            {
                DiscountType = o.Type, DiscountValue = o.Value, IsActive = true, StartDate = Now.AddDays(-1), EndDate = Now.AddDays(1)
            }).ToList()
        };
        db.ServiceSubscriptions.Add(service);
        await db.SaveChangesAsync();
        return service.Id;
    }

    private async Task<int> OfferWithCodeAsync(int service, int promo, decimal percent)
    {
        await using var db = _fixture.CreateContext();
        var offer = new ServiceOffer
        {
            ServiceSubscriptionId = service, PromoCodeId = promo, DiscountType = ServiceDiscountType.Percentage, DiscountValue = percent,
            IsActive = true, StartDate = Now.AddDays(-1), EndDate = Now.AddDays(1)
        };
        db.Add(offer);
        await db.SaveChangesAsync();
        return offer.Id;
    }

    private async Task<int> ProductAsync(decimal price, params decimal[] variants)
    {
        await using var db = _fixture.CreateContext();
        var tag = Tag();
        var product = new Product
        {
            Title = tag, Description = "", Price = price, ListPrice = price, StockQuantity = 20,
            ProductType = variants.Length > 0 ? ProductType.Variable : ProductType.Simple,
            Category = new Category { Name = tag }, Brand = new Brand { Name = tag }
        };
        db.Products.Add(product);
        await db.SaveChangesAsync();
        db.AddRange(variants.Select(v => new ProductVariant { ProductId = product.Id, Price = v, StockQuantity = 20 }));
        await db.SaveChangesAsync();
        return product.Id;
    }

    private async Task<int> FlashAsync(int product, decimal price, int left, int? variant = null)
    {
        await using var db = _fixture.CreateContext();
        var item = new FlashSaleItem
        {
            ProductId = product, ProductVariantId = variant, FlashSalePrice = price, FlashSaleQuantity = left,
            FlashSale = new FlashSale { Name = Tag(), IsActive = true, StartDate = Now.AddDays(-1), EndDate = Now.AddDays(1) }
        };
        db.FlashSaleItems.Add(item);
        await db.SaveChangesAsync();
        return item.Id;
    }

    private async Task SetFlashAsync(int product, decimal price)
    {
        await using var db = _fixture.CreateContext();
        await db.FlashSaleItems.Where(i => i.ProductId == product).ExecuteUpdateAsync(s => s.SetProperty(i => i.FlashSalePrice, price));
    }

    private sealed class Clock : IDateTimeProvider
    {
        public DateTime Now { get; set; } = PromoDatabaseTests.Now;
        public DateTime UtcNow => Now.AddHours(-4);
    }
}
