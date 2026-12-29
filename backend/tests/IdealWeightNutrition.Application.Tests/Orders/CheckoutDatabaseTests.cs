using System.Reflection;
using IdealWeightNutrition.Api;
using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Application.Tests.Payments;
using IdealWeightNutrition.Contracts.Cart;
using IdealWeightNutrition.Contracts.Checkout;
using IdealWeightNutrition.Domain.Catalogue;
using IdealWeightNutrition.Domain.Checkout;
using IdealWeightNutrition.Domain.Constants;
using IdealWeightNutrition.Domain.Identity;
using IdealWeightNutrition.Domain.Promotions;
using IdealWeightNutrition.Infrastructure.Persistence;
using IdealWeightNutrition.Infrastructure.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using MsOptions = Microsoft.Extensions.Options.Options;

namespace IdealWeightNutrition.Application.Tests.Orders;

/// <summary>CUS-04 (company accounts) and CUS-05 (one order per checkout key).</summary>
[Trait("Category", "Database")]
public sealed class CheckoutDatabaseTests : IClassFixture<LocalDbFixture>
{
    private readonly LocalDbFixture _fixture;
    private readonly IDistributedCache _cache = new MemoryDistributedCache(MsOptions.Create(new MemoryDistributedCacheOptions()));
    private readonly Clock _clock = new();
    private readonly IPaymentService _payments = DispatchProxy.Create<IPaymentService, FakeGateway>();
    private readonly IOrderAccessTokenService _tokens = new OrderAccessTokenService(new EphemeralDataProtectionProvider());

    private readonly IPaymentKeyService _keys = new PaymentKeyService(new EphemeralDataProtectionProvider());
    private readonly IOtpService _otp = DispatchProxy.Create<IOtpService, FakeOtp>();

    public CheckoutDatabaseTests(LocalDbFixture fixture) => _fixture = fixture;

    private HashSet<string> VerifiedEmails => ((FakeOtp)(object)_otp).Verified;

    private FakeGateway Gateway => (FakeGateway)(object)_payments;

    private readonly IOrderNotificationService _messages = NoOp<IOrderNotificationService>.Create();

    [Fact]
    public async Task A_company_is_offered_the_invoice_and_can_order_with_it()
    {
        var (product, city) = await ShopAsync();
        var company = await CompanyUserAsync();
        await using var db = _fixture.CreateContext();
        await Cart(db).AddItemAsync(company, null, new AddCartItemRequest { ProductId = product });

        var offered = await Checkout(db).GetPaymentMethodsAsync(120, company);
        Assert.Equal([PaymentMethods.Cod], offered.Methods.Select(m => m.Id));
        Assert.DoesNotContain(PaymentMethods.Cod, (await Checkout(db).GetPaymentMethodsAsync(120, null)).Methods.Select(m => m.Id));

        var request = Request("buyer@company.test", city, PaymentMethods.Cod, Key());
        var order = await Checkout(db).CreateOrderAsync(company, null, request);
        Assert.Equal((OrderStatuses.Paid, PaymentStatuses.DelayedPayment, false), (order.OrderStatus, order.PaymentStatus, order.RequiresPaymentAction));
        Assert.Equal(order.OrderId, Assert.Single(NoOp<IOrderNotificationService>.Calls(_messages)).Args[0]);

        // The answer got lost. The cart is empty by now, and the same order is still found.
        var again = await Checkout(db).CreateOrderAsync(company, null, request);
        Assert.Equal(order.OrderId, again.OrderId);
        Assert.Equal(1, await OrdersAsync("buyer@company.test"));
    }

    /// <summary>2 + 2,147,483,647 is a negative number in 32 bits: such a line would pay for the rest of the cart.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_quantity_can_never_become_negative(bool signedIn)
    {
        var (product, city) = await ShopAsync();
        var user = signedIn ? await CompanyUserAsync() : null;
        await using var db = _fixture.CreateContext();
        var combo = new ComboOffer
        {
            Name = "Pack", NameAr = "Pack", ComboPrice = 80, StartDate = _clock.Now.AddDays(-1), EndDate = _clock.Now.AddDays(1),
            IsActive = true, MinimumQuantity = 1, Items = { new ComboOfferItem { ProductId = product, Quantity = 1, IsRequired = true } }
        };
        db.ComboOffers.Add(combo);
        await db.SaveChangesAsync();
        var cart = Cart(db);
        var guest = signedIn ? null : cart.CreateGuestCartId();

        foreach (var item in new[] { new AddCartItemRequest { ProductId = product }, new AddCartItemRequest { ProductId = product, ComboOfferId = combo.Id } })
        {
            await cart.AddItemAsync(user, guest, item);
            var more = new AddCartItemRequest { ProductId = item.ProductId, ComboOfferId = item.ComboOfferId, Quantity = int.MaxValue };
            var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => cart.AddItemAsync(user, guest, more));
            Assert.StartsWith("Only 10 ", refused.Message);
        }

        Assert.Equal(180, (await cart.GetCartAsync(user, guest)).Total);
        if (user is null)
            return;

        // Such a line saved by an older version is not sold either.
        await db.ShoppingCartLines.Where(l => l.ApplicationUserId == user && l.ComboOfferId != null)
            .ExecuteUpdateAsync(s => s.SetProperty(l => l.Count, -1));
        await using var later = _fixture.CreateContext();
        var order = Request("buyer@company.test", city, PaymentMethods.Cod, Key(), total: 40);
        var checkout = await Assert.ThrowsAsync<InvalidOperationException>(() => Checkout(later).CreateOrderAsync(user, null, order));
        Assert.Equal("Quantity must be at least 1.", checkout.Message);
    }

    // ---- CUS-53

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_same_product_added_many_times_at_once_stays_one_line(bool asCombo)
    {
        var (product, _) = await ShopAsync(stock: 50);
        var user = $"shopper-{Guid.NewGuid():N}";
        int? comboId = null;
        if (asCombo)
        {
            await using var db = _fixture.CreateContext();
            var combo = new ComboOffer
            {
                Name = "Pack", NameAr = "Pack", ComboPrice = 80, StartDate = _clock.Now.AddDays(-1), EndDate = _clock.Now.AddDays(1),
                IsActive = true, MinimumQuantity = 1, Items = { new ComboOfferItem { ProductId = product, Quantity = 1, IsRequired = true } }
            };
            db.ComboOffers.Add(combo);
            await db.SaveChangesAsync();
            comboId = combo.Id;
        }

        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(async () =>
        {
            await using var db = _fixture.CreateContext();
            await Cart(db).AddItemAsync(user, null, new AddCartItemRequest { ProductId = product, ComboOfferId = comboId });
        })));

        await using var later = _fixture.CreateContext();
        var line = Assert.Single(await later.ShoppingCartLines.Where(l => l.ApplicationUserId == user).ToListAsync());
        Assert.Equal(8, line.Count);
    }

    [Fact]
    public async Task A_guest_loses_nothing_that_is_added_at_the_same_moment()
    {
        var (first, _) = await ShopAsync(stock: 50);
        var (second, _) = await ShopAsync(stock: 50);
        var guest = Guid.NewGuid().ToString("N");

        await Task.WhenAll(Enumerable.Range(0, 8).Select(i => Task.Run(async () =>
        {
            await using var db = _fixture.CreateContext();
            await Cart(db).AddItemAsync(null, guest, new AddCartItemRequest { ProductId = i % 2 == 0 ? first : second });
        })));

        var lines = (await new GuestCartStore(_cache).GetAsync(guest, CancellationToken.None)).Items;
        Assert.Equal([(first, 4), (second, 4)], lines.Select(l => (l.ProductId, l.Quantity)).OrderBy(l => l.ProductId));
    }

    [Fact]
    public async Task A_guest_cart_moved_by_two_sign_ins_at_once_is_moved_once()
    {
        var (product, _) = await ShopAsync(stock: 50);
        var user = $"shopper-{Guid.NewGuid():N}";
        var guest = Guid.NewGuid().ToString("N");
        await using (var db = _fixture.CreateContext())
            await Cart(db).AddItemAsync(null, guest, new AddCartItemRequest { ProductId = product, Quantity = 2 });

        await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Task.Run(async () =>
        {
            await using var db = _fixture.CreateContext();
            await Cart(db).MergeGuestCartAsync(user, guest);
        })));

        await using var later = _fixture.CreateContext();
        var line = Assert.Single(await later.ShoppingCartLines.Where(l => l.ApplicationUserId == user).ToListAsync());
        Assert.Equal(2, line.Count);
    }

    [Fact]
    public async Task Nobody_is_told_about_an_online_order_before_it_is_paid()
    {
        var (product, city) = await ShopAsync();
        var (email, guest) = await GuestAsync(product);
        await using var db = _fixture.CreateContext();

        var order = await Checkout(db).CreateOrderAsync(null, guest, Request(email, city, PaymentMethods.Geidea, Key()));

        Assert.True(order.RequiresPaymentAction);
        Assert.Empty(NoOp<IOrderNotificationService>.Calls(_messages));
    }

    [Fact]
    public async Task The_same_order_sent_many_times_at_once_is_placed_once()
    {
        var (product, city) = await ShopAsync(stock: 1);
        var (email, guest) = await GuestAsync(product);
        var request = Request(email, city, PaymentMethods.Geidea, Key());
        Gateway.Delay = TimeSpan.FromMilliseconds(300);

        var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Task.Run(async () =>
        {
            await using var db = _fixture.CreateContext();
            try
            {
                return (Order: await Checkout(db).CreateOrderAsync(null, guest, request), Error: "");
            }
            catch (InvalidOperationException ex)
            {
                return (Order: null!, Error: ex.Message);
            }
        })));

        Assert.Equal(1, await OrdersAsync(email));
        Assert.Equal(1, Gateway.Started);
        var placed = results.First(r => r.Order is not null).Order;
        Assert.All(results, r => Assert.True(r.Order?.OrderId == placed.OrderId || r.Error.StartsWith("Your order is already being placed"), r.Error));

        await using var later = _fixture.CreateContext();
        var again = await Checkout(later).CreateOrderAsync(null, guest, request);
        Assert.Equal((placed.OrderId, "session-1", true), (again.OrderId, again.PaymentSessionId, again.RequiresPaymentAction));
        Assert.True(_tokens.IsValid(placed.OrderId, null, email, again.AccessToken));
    }

    [Fact]
    public async Task A_paid_order_is_not_paid_again_when_its_answer_got_lost()
    {
        var (product, city) = await ShopAsync();
        var (email, guest) = await GuestAsync(product);
        var request = Request(email, city, PaymentMethods.Tabby, Key());
        await using var db = _fixture.CreateContext();
        var order = await Checkout(db).CreateOrderAsync(null, guest, request);
        await SetStatusAsync(order.OrderId, OrderStatuses.Paid, PaymentStatuses.Paid);

        var again = await Checkout(db).CreateOrderAsync(null, guest, request);

        Assert.Equal((order.OrderId, false, null), (again.OrderId, again.RequiresPaymentAction, again.PaymentRedirectUrl));
    }

    [Fact]
    public async Task A_cancelled_or_never_started_order_gives_its_key_back()
    {
        var (product, city) = await ShopAsync();
        var (email, guest) = await GuestAsync(product);
        var request = Request(email, city, PaymentMethods.Geidea, Key());
        await using var db = _fixture.CreateContext();

        Gateway.Fails = true;
        await Assert.ThrowsAsync<InvalidOperationException>(() => Checkout(db).CreateOrderAsync(null, guest, request));
        Gateway.Fails = false;
        db.ChangeTracker.Clear();
        var second = await Checkout(db).CreateOrderAsync(null, guest, request);
        await SetStatusAsync(second.OrderId, OrderStatuses.Cancelled, PaymentStatuses.Rejected);
        db.ChangeTracker.Clear();
        var third = await Checkout(db).CreateOrderAsync(null, guest, request);

        Assert.NotEqual(second.OrderId, third.OrderId);
        Assert.Equal(3, await OrdersAsync(email));
        Assert.Equal(third.OrderId, await db.OrderHeaders.Where(o => o.CheckoutKey == request.CheckoutKey).Select(o => o.Id).SingleAsync());
    }

    [Fact]
    public async Task A_key_opens_only_the_order_it_was_made_for()
    {
        var (product, city) = await ShopAsync();
        var (email, guest) = await GuestAsync(product);
        var key = Key();
        await using var db = _fixture.CreateContext();
        await Checkout(db).CreateOrderAsync(null, guest, Request(email, city, PaymentMethods.Geidea, key));

        foreach (var other in new[]
        {
            Request("someone-else@example.test", city, PaymentMethods.Geidea, key),
            Request(email, city, PaymentMethods.Tabby, key),
            Request(email, city, PaymentMethods.Geidea, key, street: "Another street")
        })
        {
            var error = await Assert.ThrowsAsync<InvalidOperationException>(() => Checkout(db).CreateOrderAsync(null, guest, other));
            Assert.StartsWith("This order was already placed with other details", error.Message);
        }

        var signedIn = await Assert.ThrowsAsync<InvalidOperationException>(
            () => Checkout(db).CreateOrderAsync("another-user", null, Request(email, city, PaymentMethods.Geidea, key)));
        Assert.StartsWith("This order was already placed with other details", signedIn.Message);
    }

    [Fact]
    public async Task A_page_without_a_key_still_orders()
    {
        var (product, city) = await ShopAsync();
        var (email, guest) = await GuestAsync(product);
        await using var db = _fixture.CreateContext();
        await Checkout(db).CreateOrderAsync(null, guest, Request(email, city, PaymentMethods.Geidea, null));
        await Checkout(db).CreateOrderAsync(null, guest, Request(email, city, PaymentMethods.Geidea, null));
        Assert.Equal(2, await OrdersAsync(email));
    }

    /// <summary>PAY-12: a return later gives back exactly this line's share.</summary>
    [Fact]
    public async Task Each_line_records_its_part_of_the_promo_discount()
    {
        var (product, city) = await ShopAsync();
        var (leftOut, _) = await ShopAsync();
        var (email, guest) = await GuestAsync(product);
        await using var db = _fixture.CreateContext();
        db.PromoCodes.Add(new PromoCode
        {
            Code = "SHARE10", Description = "", DiscountType = DiscountType.Percentage, DiscountValue = 10, IsActive = true,
            StartDate = _clock.Now.AddDays(-1), EndDate = _clock.Now.AddDays(1), CreatedDate = _clock.Now,
            ExcludedProducts = [new PromoCodeExcludedProduct { ProductId = leftOut }]
        });
        await db.SaveChangesAsync();
        await Cart(db).AddItemAsync(null, guest, new AddCartItemRequest { ProductId = leftOut });
        await Cart(db).ApplyPromoAsync(null, guest, new ApplyPromoRequest { Code = "SHARE10" });

        var order = await Checkout(db).CreateOrderAsync(null, guest, Request(email, city, PaymentMethods.Geidea, Key(), total: 210));

        var shares = await db.OrderDetails.AsNoTracking()
            .Where(d => d.OrderHeaderId == order.OrderId)
            .ToDictionaryAsync(d => d.ProductId, d => d.PromoCodeDiscountAmount);
        Assert.Equal((10m, 0m), (shares[product], shares[leftOut]));
    }

    [Fact]
    public async Task The_script_adds_the_key_and_can_run_twice()
    {
        var fixture = new LocalDbFixture();
        await fixture.InitializeAsync();
        try
        {
            await using var db = fixture.CreateContext();
            await db.Database.ExecuteSqlRawAsync("DROP INDEX IX_orderHeaders_CheckoutKey ON orderHeaders; ALTER TABLE orderHeaders DROP COLUMN CheckoutKey;");
            const string script = "backend/sql/2026-12-checkout-key.sql";
            Assert.Contains(script, await DatabaseInitializer.FindMissingScriptsAsync(db, default));

            await DatabaseInitializer.EnsureCheckoutKeyAsync(db, NullLogger.Instance);
            await DatabaseInitializer.EnsureCheckoutKeyAsync(db, NullLogger.Instance);

            Assert.DoesNotContain(script, await DatabaseInitializer.FindMissingScriptsAsync(db, default));
            db.OrderHeaders.AddRange(new OrderHeader(), new OrderHeader(), new OrderHeader { CheckoutKey = "a" });
            await db.SaveChangesAsync();
            db.OrderHeaders.Add(new OrderHeader { CheckoutKey = "a" });
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }
        finally
        {
            await fixture.DisposeAsync();
        }
    }

    // ---- helpers

    private static string Key() => Guid.NewGuid().ToString();

    [Fact]
    public async Task Only_someone_who_confirmed_the_email_learns_that_it_has_an_account()
    {
        var email = $"{Guid.NewGuid():N}@example.test";
        await using var db = _fixture.CreateContext();
        db.Users.Add(new ApplicationUser { UserName = email, Email = email, Name = "Known" });
        await db.SaveChangesAsync();

        Assert.False((await Checkout(db).GetCheckoutEmailStatusAsync(email)).AccountExists);
        VerifiedEmails.Add(email);
        Assert.True((await Checkout(db).GetCheckoutEmailStatusAsync(email)).AccountExists);
    }

    [Fact]
    public async Task An_account_is_never_created_for_an_email_that_was_not_confirmed()
    {
        var (product, city) = await ShopAsync();
        var email = $"{Guid.NewGuid():N}@example.test";
        await using var db = _fixture.CreateContext();
        db.OrderHeaders.Add(new OrderHeader
        {
            Email = email, IsGuestOrder = true, Name = "Before", PhoneNumber = "1", StreetAddress = "S", City = "Dubai", State = "UAE", PostalCode = "00000"
        });
        await db.SaveChangesAsync();
        var guest = Guid.NewGuid().ToString("N");
        await Cart(db).AddItemAsync(null, guest, new AddCartItemRequest { ProductId = product });

        // The email ordered before, so a plain guest order needs no code. An account does.
        var request = Request(email, city, PaymentMethods.Geidea, Key(), account: true);
        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => Checkout(db).CreateOrderAsync(null, guest, request));
        Assert.Equal("Please verify your email with the one-time code.", refused.Message);
        Assert.False(await db.Users.AnyAsync(u => u.Email == email));
    }

    [Fact]
    public async Task The_payment_state_of_an_order_is_shown_only_with_proof()
    {
        await using var db = _fixture.CreateContext();
        var owner = new ApplicationUser { UserName = Key(), Name = "Owner" };
        var guest = new OrderHeader { Email = "g@example.test", IsGuestOrder = true, Name = "G", PhoneNumber = "1", StreetAddress = "S", City = "Dubai", State = "UAE", PostalCode = "00000" };
        var owned = new OrderHeader { Email = "o@example.test", ApplicationUserId = owner.Id, Name = "O", PhoneNumber = "1", StreetAddress = "S", City = "Dubai", State = "UAE", PostalCode = "00000" };
        db.AddRange(owner, guest, owned);
        await db.SaveChangesAsync();
        var orders = new PlacedOrders(db, _cache, _tokens, _keys, _clock);
        Task<bool> May(OrderHeader order, string? user = null, string? key = null, string? link = null) =>
            orders.MaySeePaymentAsync(order.Id, user, new CompletePaymentRequest { PaymentKey = key, AccessToken = link }, default);

        Assert.True(await May(guest, key: _keys.ForOrder(guest.Id)));
        Assert.True(await May(guest, link: _tokens.Create(guest.Id, null, guest.Email)));
        Assert.True(await May(owned, user: owner.Id));
        // Bought as a guest and linked to an account that is not signed in here.
        Assert.True(await May(owned, key: _keys.ForOrder(owned.Id)));

        Assert.False(await May(guest));
        Assert.False(await May(guest, user: owner.Id));
        Assert.False(await May(owned));
        Assert.False(await May(owned, key: _keys.ForOrder(guest.Id)));
        Assert.False(await May(guest, key: _keys.ForServicePurchase(guest.Id)));
        Assert.False(await orders.MaySeePaymentAsync(int.MaxValue, null, new CompletePaymentRequest(), default));
    }

    private static CreateOrderRequest Request(string email, int city, string method, string? key, string street = "1 Test Street", decimal total = 120, bool account = false) => new()
    {
        Name = "Test", Email = email, PhoneNumber = "0500000000", StreetAddress = street,
        CityId = city, PaymentMethod = method, ExpectedTotal = total, CheckoutKey = key, CreateAccountForGuest = account
    };

    private CartService Cart(AppDbContext db) => TestCarts.Create(db, _cache, _clock);

    private CheckoutService Checkout(AppDbContext db)
    {
        var holds = new OwnStockHolds(db, new GuestCartStore(_cache));
        var users = new UserManager<ApplicationUser>(
            new UserStore<ApplicationUser>(db), null!, null!, [], [],
            new UpperInvariantLookupNormalizer(), new IdentityErrorDescriber(), null!, NullLogger<UserManager<ApplicationUser>>.Instance);
        return new CheckoutService(
            db, Cart(db), new PromoCodeService(db, _clock),
            new InventoryService(db, _clock, NoOp<IAdminNotificationService>.Create(), NoOp<IStockNotificationFulfillmentService>.Create(),
                holds, NullLogger<InventoryService>.Instance),
            _otp, NoOp<IEmailService>.Create(), users, _clock, _payments,
            new GuestAccountService(users, NoOp<IEmailService>.Create(), MsOptions.Create(new Infrastructure.Options.AppUrlOptions()), NullLogger<GuestAccountService>.Instance),
            _messages, holds,
            new PlacedOrders(db, _cache, _tokens, _keys, _clock), NullLogger<CheckoutService>.Instance);
    }

    private async Task<(int Product, int City)> ShopAsync(int stock = 10)
    {
        await using var db = _fixture.CreateContext();
        var city = new City { Name = "Dubai", Emirate = "Dubai", DeliveryCharge = 20, IsActive = true };
        var product = new Product
        {
            Title = "Whey", Description = "", Price = 100, ListPrice = 100, StockQuantity = stock,
            Category = new Category { Name = "c" }, Brand = new Brand { Name = "b" }
        };
        db.AddRange(city, product);
        await db.SaveChangesAsync();
        return (product.Id, city.Id);
    }

    /// <summary>A guest who ordered before (so no email code is needed), with one unit in the cart.</summary>
    private async Task<(string Email, string Guest)> GuestAsync(int product)
    {
        await using var db = _fixture.CreateContext();
        var email = $"{Guid.NewGuid():N}@example.test";
        db.OrderHeaders.Add(new OrderHeader { Email = email, Name = "earlier", OrderStatus = OrderStatuses.Delivered });
        await db.SaveChangesAsync();
        var cart = Cart(db);
        var guest = cart.CreateGuestCartId();
        await cart.AddItemAsync(null, guest, new AddCartItemRequest { ProductId = product });
        return (email, guest);
    }

    private async Task<string> CompanyUserAsync()
    {
        await using var db = _fixture.CreateContext();
        var company = new Company { Name = "Gym" };
        db.Companies.Add(company);
        await db.SaveChangesAsync();
        var user = new ApplicationUser { UserName = Key(), Email = "buyer@company.test", CompanyId = company.Id };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user.Id;
    }

    /// <summary>Orders placed by the test, without the earlier one.</summary>
    private async Task<int> OrdersAsync(string email)
    {
        await using var db = _fixture.CreateContext();
        return await db.OrderHeaders.CountAsync(o => o.Email == email && o.Name != "earlier");
    }

    private async Task SetStatusAsync(int order, string status, string payment)
    {
        await using var db = _fixture.CreateContext();
        await db.OrderHeaders.Where(o => o.Id == order).ExecuteUpdateAsync(s => s
            .SetProperty(o => o.OrderStatus, status).SetProperty(o => o.PaymentStatus, payment));
    }

    private sealed class Clock : IDateTimeProvider
    {
        public DateTime Now => new(2026, 12, 24, 12, 0, 0);
        public DateTime UtcNow => Now.AddHours(-4);
    }
}

/// <summary>A payment provider that starts payments and counts them.</summary>
public class FakeGateway : NoOp<IPaymentService>
{
    private int _started;

    public int Started => _started;
    public bool Fails { get; set; }
    public TimeSpan Delay { get; set; }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => targetMethod!.Name switch
    {
        nameof(IPaymentService.GetAvailableMethodsAsync) => Task.FromResult(new PaymentMethodsResponse
        {
            Methods = new[] { PaymentMethods.Cod, PaymentMethods.Geidea, PaymentMethods.Tabby }
                .Select(id => new PaymentMethodOptionDto { Id = id, Label = id, Available = true })
                .ToList()
        }),
        nameof(IPaymentService.InitiateAsync) => StartAsync(),
        _ => base.Invoke(targetMethod, args)
    };

    private async Task<PaymentInitiationResult> StartAsync()
    {
        await Task.Delay(Delay);
        if (Fails)
            throw new InvalidOperationException("The gateway is down.");
        var number = Interlocked.Increment(ref _started);
        return new PaymentInitiationResult { SessionId = $"session-{number}", RedirectUrl = $"https://pay.test/{number}" };
    }
}

/// <summary>Knows which emails were confirmed with a code.</summary>
public class FakeOtp : DispatchProxy
{
    public HashSet<string> Verified { get; } = [];

    protected override object? Invoke(MethodInfo? method, object?[]? args) =>
        method!.Name switch
        {
            nameof(IOtpService.IsEmailVerifiedAsync) => Task.FromResult(Verified.Contains((string)args![0]!)),
            nameof(IOtpService.ConsumeVerificationAsync) => Task.CompletedTask,
            _ => throw new NotSupportedException(method.Name)
        };
}
