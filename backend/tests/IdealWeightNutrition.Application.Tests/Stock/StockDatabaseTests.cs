using IdealWeightNutrition.Api;
using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Application.Tests.Payments;
using IdealWeightNutrition.Contracts.Admin;
using IdealWeightNutrition.Contracts.Cart;
using IdealWeightNutrition.Domain.Cart;
using IdealWeightNutrition.Domain.Catalogue;
using IdealWeightNutrition.Domain.Checkout;
using IdealWeightNutrition.Domain.Constants;
using IdealWeightNutrition.Domain.Identity;
using IdealWeightNutrition.Domain.Promotions;
using IdealWeightNutrition.Infrastructure.Options;
using IdealWeightNutrition.Infrastructure.Persistence;
using IdealWeightNutrition.Infrastructure.Services;
using IdealWeightNutrition.Utility;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using MsOptions = Microsoft.Extensions.Options.Options;

namespace IdealWeightNutrition.Application.Tests.Stock;

/// <summary>STK-01 to STK-04: stock is held once, given back once, and never written over.</summary>
[Trait("Category", "Database")]
public sealed class StockDatabaseTests : IClassFixture<LocalDbFixture>
{
    private readonly LocalDbFixture _fixture;
    private readonly GuestCartStore _guestCarts = new(new MemoryDistributedCache(MsOptions.Create(new MemoryDistributedCacheOptions())));

    public StockDatabaseTests(LocalDbFixture fixture) => _fixture = fixture;

    // ---- STK-01: the last unit is sold once

    [Fact]
    public async Task Only_one_of_several_orders_gets_the_last_unit()
    {
        var product = await ProductAsync(stock: 1);
        var orders = new List<int>();
        for (var i = 0; i < 6; i++)
            orders.Add(await OrderAsync((product, null, 1)));

        var results = await Task.WhenAll(orders.Select(TryReserveAsync));

        Assert.Single(results, ok => ok);
        Assert.Equal(0, await StockAsync(product));
        await using var db = _fixture.CreateContext();
        Assert.Equal(1, await db.OrderHeaders.CountAsync(o => orders.Contains(o.Id) && o.StockTaken == true));
    }

    [Fact]
    public async Task A_payment_does_not_take_the_held_stock_a_second_time()
    {
        var product = await ProductAsync(stock: 10);
        var order = await OrderAsync((product, null, 2));
        Assert.True(await TryReserveAsync(order));

        await PayAsync(order);

        Assert.Equal(8, await StockAsync(product));
    }

    [Fact]
    public async Task An_unpaid_order_gives_its_stock_back_once_when_it_expires()
    {
        var product = await ProductAsync(stock: 10);
        var order = await OrderAsync((product, null, 2));
        await TryReserveAsync(order);

        await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => ExpireAsync(order)));

        Assert.Equal(10, await StockAsync(product));
    }

    [Fact]
    public async Task Expiring_an_older_order_that_never_took_stock_adds_none()
    {
        var product = await ProductAsync(stock: 10);
        await ExpireAsync(await OrderAsync((product, null, 2)));
        Assert.Equal(10, await StockAsync(product));
    }

    [Fact]
    public async Task A_payment_after_the_stock_was_sold_is_accepted_and_reported_as_short()
    {
        var product = await ProductAsync(stock: 3);
        var late = await OrderAsync((product, null, 3));
        await TryReserveAsync(late);
        await ExpireAsync(late);
        Assert.True(await TryReserveAsync(await OrderAsync((product, null, 2))));

        await PayAsync(late);

        await using (var db = _fixture.CreateContext())
        {
            var order = await db.OrderHeaders.Include(o => o.Details).SingleAsync(o => o.Id == late);
            Assert.Equal((OrderStatuses.Paid, PaymentStatuses.Paid), (order.OrderStatus, order.PaymentStatus));
            Assert.Equal(2, order.Details.Single().StockShort);
            Assert.Equal(1, await db.OrderAuditLogs.CountAsync(a => a.OrderHeaderId == late && a.Action == "Stock Short"));
        }

        Assert.Equal(0, await StockAsync(product));

        // Only the one unit it really took comes back.
        await using (var db = _fixture.CreateContext())
            Assert.True(await Inventory(db).RestoreStockForOrderAsync(late));
        Assert.Equal(1, await StockAsync(product));
    }

    [Fact]
    public async Task Lowering_a_short_line_first_drops_the_units_it_never_had()
    {
        var product = await ProductAsync(stock: 1);
        var order = await OrderAsync((product, null, 3));
        await using var db = _fixture.CreateContext();
        Assert.True(await Inventory(db).DeductStockForOrderAsync(order));
        var line = await db.OrderDetails.Where(d => d.OrderHeaderId == order).Select(d => d.Id).SingleAsync();

        await Inventory(db).AdjustStockForLineAsync(line, -2);
        Assert.Equal(0, await StockAsync(product));
        await Inventory(db).AdjustStockForLineAsync(line, -1);
        Assert.Equal(1, await StockAsync(product));
    }

    [Fact]
    public async Task A_customer_who_tries_again_can_buy_the_unit_they_are_holding()
    {
        var product = await ProductAsync(stock: 1);
        var other = await ProductAsync(stock: 5);
        var user = await UserAsync();
        var first = await OrderAsync(user, (product, null, 1));
        var unrelated = await OrderAsync(user, (other, null, 1));
        await TryReserveAsync(first);
        await TryReserveAsync(unrelated);

        await using var db = _fixture.CreateContext();
        var own = await Holds(db).FindOrdersAsync(user, null, default);
        Assert.Equal([first, unrelated], own);
        CartItemDto[] cart = [Item(product, null, 1)];
        await Inventory(db).EnsureStockAvailableAsync(cart, own);
        await Assert.ThrowsAsync<InvalidOperationException>(() => Inventory(db).EnsureStockAvailableAsync(cart, []));

        var retry = await OrderAsync(user, (product, null, 1));
        await ReserveAsync(db, retry, own);

        Assert.Equal(0, await StockAsync(product));
        Assert.Equal((false, true, true), (await HoldsStockAsync(first), await HoldsStockAsync(retry), await HoldsStockAsync(unrelated)));
        await ExpireAsync(first);
        Assert.Equal(0, await StockAsync(product));
        await ExpireAsync(retry);
        Assert.Equal(1, await StockAsync(product));
    }

    [Fact]
    public async Task A_guest_is_recognised_by_the_cart_and_a_paid_order_keeps_its_stock()
    {
        var product = await ProductAsync(stock: 1);
        var first = await OrderAsync((product, null, 1));
        await TryReserveAsync(first);
        await _guestCarts.SaveAsync("cart", new GuestCart { OpenOrderIds = [first] }, default);

        await using var db = _fixture.CreateContext();
        Assert.Empty(await Holds(db).FindOrdersAsync(null, "someone-else", default));
        var own = await Holds(db).FindOrdersAsync(null, "cart", default);
        Assert.Equal([first], own);

        await PayAsync(first);
        var retry = await OrderAsync((product, null, 1));
        await Assert.ThrowsAsync<InvalidOperationException>(() => ReserveAsync(db, retry, own));
        Assert.True(await HoldsStockAsync(first));
        Assert.NotEqual(true, await HoldsStockAsync(retry));
    }

    [Fact]
    public async Task The_background_job_frees_stock_a_cancelled_order_still_holds()
    {
        var product = await ProductAsync(stock: 4);
        var order = await OrderAsync((product, null, 4));
        await TryReserveAsync(order);
        await using var db = _fixture.CreateContext();
        await db.OrderHeaders.Where(o => o.Id == order).ExecuteUpdateAsync(s => s
            .SetProperty(o => o.OrderStatus, OrderStatuses.Cancelled)
            .SetProperty(o => o.PaymentStatus, PaymentStatuses.Rejected));

        await Payments(db).VerifyPendingPaymentsAsync();

        Assert.Equal(4, await StockAsync(product));
    }

    // ---- STK-02: no change is lost

    [Fact]
    public async Task Parallel_orders_each_lower_the_stock()
    {
        var product = await ProductAsync(stock: 20);
        var orders = new List<int>();
        for (var i = 0; i < 8; i++)
            orders.Add(await OrderAsync((product, null, 1)));

        await Task.WhenAll(orders.Select(PayAsync));

        Assert.Equal(12, await StockAsync(product));
    }

    [Fact]
    public async Task Orders_for_the_same_goods_in_another_order_do_not_block_each_other()
    {
        var a = await ProductAsync(stock: 50);
        var b = await ProductAsync(stock: 50);
        var orders = new List<int>();
        for (var i = 0; i < 10; i++)
            orders.Add(i % 2 == 0 ? await OrderAsync((a, null, 1), (b, null, 1)) : await OrderAsync((b, null, 1), (a, null, 1)));

        var results = await Task.WhenAll(orders.Select(TryReserveAsync));

        Assert.All(results, Assert.True);
        Assert.Equal((40, 40), (await StockAsync(a), await StockAsync(b)));
    }

    [Fact]
    public async Task Simultaneous_checkouts_and_payments_never_block_each_other_in_a_circle()
    {
        var a = await ProductAsync(stock: 200);
        var b = await ProductAsync(stock: 200);
        var paid = new List<int>();
        for (var i = 0; i < 20; i++)
            paid.Add(await OrderAsync((b, null, 1), (a, null, 1)));

        await Task.WhenAll(
            Task.WhenAll(paid.Select(PayAsync)),
            Task.WhenAll(Enumerable.Range(0, 20).Select(i => CheckoutAsync(i % 2 == 0 ? [a, b] : [b, a]))));

        Assert.Equal((160, 160), (await StockAsync(a), await StockAsync(b)));
    }

    /// <summary>The database steps of a checkout, in the order CheckoutService does them.</summary>
    private async Task CheckoutAsync(int[] products)
    {
        await using var db = _fixture.CreateContext();
        await using var transaction = await db.Database.BeginTransactionAsync();
        var order = new OrderHeader
        {
            Name = "x", PhoneNumber = "0", StreetAddress = "", City = "Dubai", OrderDate = DateTime.UtcNow, OrderTotal = 1,
            PaymentMethod = PaymentMethods.Geidea, PaymentStatus = PaymentStatuses.Pending, OrderStatus = OrderStatuses.Pending
        };
        db.OrderHeaders.Add(order);
        await db.SaveChangesAsync();
        var lines = products.Select(p => new OrderDetail { OrderHeaderId = order.Id, ProductId = p, Count = 1, Price = 1 }).ToList();
        await Inventory(db).ReserveStockForOrderAsync(order.Id, lines, []);
        db.OrderDetails.AddRange(lines);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    }

    [Fact]
    public async Task Two_cart_lines_cannot_use_the_same_unit_twice()
    {
        var product = await ProductAsync(stock: 3);
        await using var db = _fixture.CreateContext();
        var combo = new ComboOffer
        {
            Name = "Duo", IsActive = true, StartDate = DateTime.UtcNow.AddDays(-1), EndDate = DateTime.UtcNow.AddDays(1),
            Items = { new ComboOfferItem { ProductId = product, Quantity = 2 } }
        };
        db.ComboOffers.Add(combo);
        await db.SaveChangesAsync();

        CartItemDto[] fits = [Item(product, null, 1), Item(product, null, 1, combo.Id)];
        await Inventory(db).EnsureStockAvailableAsync(fits, []);
        CartItemDto[] tooMany = [Item(product, null, 2), Item(product, null, 1, combo.Id)];
        await Assert.ThrowsAsync<InvalidOperationException>(() => Inventory(db).EnsureStockAvailableAsync(tooMany, []));
    }

    // ---- STK-03: only the variant's own count matters

    [Fact]
    public async Task A_variant_in_stock_can_be_bought_when_the_products_count_is_zero()
    {
        var (product, variants) = await VariableProductAsync(productStock: 0, 5, 0);
        await using var db = _fixture.CreateContext();
        await Inventory(db).EnsureStockAvailableAsync([Item(product, variants[0], 2)], []);
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => Inventory(db).EnsureStockAvailableAsync([Item(product, variants[1], 1)], []));

        Assert.True(await TryReserveAsync(await OrderAsync((product, variants[0], 2))));
        Assert.False(await TryReserveAsync(await OrderAsync((product, variants[1], 1))));

        Assert.Equal("3, 0", await VariantStockAsync(product));
        Assert.Equal(0, await StockAsync(product));
    }

    // ---- STK-04: saving a product never puts sold units back

    [Fact]
    public async Task Saving_without_touching_stock_keeps_the_sale_made_meanwhile()
    {
        var product = await ProductAsync(stock: 10);
        await PayAsync(await OrderAsync((product, null, 3)));

        await using var db = _fixture.CreateContext();
        var saved = await Products(db).UpdateProductAsync(product, Edit(title: "Renamed"));

        Assert.Equal(("Renamed", 7), (saved.Title, saved.StockQuantity));
    }

    [Theory]
    [InlineData(10)]
    [InlineData(null)] // a page opened before this version does not say what it saw
    public async Task An_edited_count_is_refused_when_stock_moved_meanwhile(int? seen)
    {
        var product = await ProductAsync(stock: 10);
        await PayAsync(await OrderAsync((product, null, 3)));

        await using (var db = _fixture.CreateContext())
        {
            var error = await Assert.ThrowsAsync<StockChangedException>(
                () => Products(db).UpdateProductAsync(product, Edit("Renamed", stock: 15, seen: seen)));
            Assert.Contains("7", error.Message);
        }

        await using var check = _fixture.CreateContext();
        var stored = await check.Products.AsNoTracking().SingleAsync(p => p.Id == product);
        Assert.Equal(7, stored.StockQuantity);
        Assert.NotEqual("Renamed", stored.Title); // nothing is half saved

        await Products(check).UpdateProductAsync(product, Edit("Renamed", stock: 12, seen: 7));
        Assert.Equal(12, await StockAsync(product));
    }

    [Fact]
    public async Task Saving_a_variant_follows_the_same_rule_and_updates_the_total()
    {
        var (product, variants) = await VariableProductAsync(productStock: 99, 5, 4);
        await PayAsync(await OrderAsync((product, variants[0], 1)));

        await using var db = _fixture.CreateContext();
        var service = Variants(db);
        await service.UpdateVariantAsync(product, variants[0], new UpdateAdminProductVariantDetailRequest { Price = 60 });
        Assert.Equal("4, 4", await VariantStockAsync(product));
        Assert.Equal(8, await StockAsync(product));

        await Assert.ThrowsAsync<StockChangedException>(() => service.UpdateVariantAsync(
            product, variants[0], new UpdateAdminProductVariantDetailRequest { Price = 60, StockQuantity = 9, ExpectedStockQuantity = 5 }));

        await using var second = _fixture.CreateContext();
        await Variants(second).UpdateVariantAsync(
            product, variants[0], new UpdateAdminProductVariantDetailRequest { Price = 60, StockQuantity = 9, ExpectedStockQuantity = 4 });
        Assert.Equal("9, 4", await VariantStockAsync(product));
        Assert.Equal(13, await StockAsync(product));
    }

    // ---- 2026-12-stock-reservation.sql

    [Fact]
    public async Task The_database_script_adds_the_columns_and_corrects_variant_products_once()
    {
        // Its own database: the script only acts when the columns do not exist yet.
        var fixture = new LocalDbFixture();
        await fixture.InitializeAsync();
        try
        {
            var (variable, _) = await VariableProductAsync(0, [5, 4], fixture);
            var simple = await ProductAsync(7, fixture);
            await using var db = fixture.CreateContext();
            await db.Database.ExecuteSqlRawAsync("""
                DECLARE @drop nvarchar(max) = N'';
                SELECT @drop += N'ALTER TABLE orderDetails DROP CONSTRAINT ' + QUOTENAME(name) + N';'
                FROM sys.default_constraints WHERE parent_object_id = OBJECT_ID(N'orderDetails')
                    AND COL_NAME(parent_object_id, parent_column_id) = N'StockShort';
                EXEC (@drop);
                ALTER TABLE orderDetails DROP COLUMN StockShort;
                ALTER TABLE orderHeaders DROP COLUMN StockTaken;
                """);
            Assert.Equal(
                ["backend/sql/2026-12-stock-reservation.sql"],
                await DatabaseInitializer.FindMissingScriptsAsync(db, default));

            await DatabaseInitializer.EnsureStockReservationAsync(db, NullLogger.Instance);

            Assert.Empty(await DatabaseInitializer.FindMissingScriptsAsync(db, default));
            Assert.Equal((9, 7), (await StockAsync(variable, fixture), await StockAsync(simple, fixture)));
            var order = await OrderAsync(null, [(simple, null, 1)], fixture);
            Assert.Null((await db.OrderHeaders.AsNoTracking().SingleAsync(o => o.Id == order)).StockTaken);

            await db.Products.Where(p => p.Id == variable).ExecuteUpdateAsync(s => s.SetProperty(p => p.StockQuantity, 1));
            await DatabaseInitializer.EnsureStockReservationAsync(db, NullLogger.Instance);
            Assert.Equal(1, await StockAsync(variable, fixture));
        }
        finally
        {
            await fixture.DisposeAsync();
        }
    }

    // ---- helpers

    private static CartItemDto Item(int product, int? variant, int quantity, int? combo = null) => new()
    {
        LineId = "1", ProductId = product, ProductVariantId = variant, ComboOfferId = combo, Title = "Item", Slug = "item",
        ImageUrl = "", Quantity = quantity, UnitPrice = 1, LineTotal = quantity, InStock = true, MaxQuantity = 99
    };

    private static UpdateAdminProductRequest Edit(string title, int? stock = null, int? seen = null) =>
        new() { Title = title, Price = 50, ListPrice = 50, StockQuantity = stock, ExpectedStockQuantity = seen };

    private async Task<int> ProductAsync(int stock, LocalDbFixture? fixture = null)
    {
        await using var db = (fixture ?? _fixture).CreateContext();
        var product = NewProduct(stock, ProductType.Simple);
        db.Products.Add(product);
        await db.SaveChangesAsync();
        return product.Id;
    }

    private Task<(int Product, int[] Variants)> VariableProductAsync(int productStock, params int[] variantStock) =>
        VariableProductAsync(productStock, variantStock, _fixture);

    private static async Task<(int Product, int[] Variants)> VariableProductAsync(int productStock, int[] variantStock, LocalDbFixture fixture)
    {
        await using var db = fixture.CreateContext();
        var product = NewProduct(productStock, ProductType.Variable);
        db.Products.Add(product);
        await db.SaveChangesAsync();
        var variants = variantStock.Select(s => new ProductVariant { ProductId = product.Id, Price = 50, StockQuantity = s }).ToList();
        foreach (var variant in variants)
        {
            db.Add(variant);
            await db.SaveChangesAsync();
        }

        return (product.Id, variants.Select(v => v.Id).ToArray());
    }

    private static Product NewProduct(int stock, ProductType type)
    {
        var tag = Guid.NewGuid().ToString("N")[..8];
        return new Product
        {
            Title = tag, Description = "", StockQuantity = stock, ProductType = type,
            Category = new Category { Name = tag }, Brand = new Brand { Name = tag }
        };
    }

    private async Task<string> UserAsync()
    {
        await using var db = _fixture.CreateContext();
        var tag = Guid.NewGuid().ToString("N")[..8];
        db.Users.Add(new ApplicationUser { Id = tag, UserName = tag, Email = $"{tag}@example.test" });
        await db.SaveChangesAsync();
        return tag;
    }

    private Task<int> OrderAsync(params (int Product, int? Variant, int Quantity)[] lines) => OrderAsync(null, lines);

    private Task<int> OrderAsync(string? user, params (int Product, int? Variant, int Quantity)[] lines) =>
        OrderAsync(user, lines, _fixture);

    /// <summary>An unpaid card order that has not taken any stock yet.</summary>
    private static async Task<int> OrderAsync(string? user, (int Product, int? Variant, int Quantity)[] lines, LocalDbFixture fixture)
    {
        await using var db = fixture.CreateContext();
        var order = new OrderHeader
        {
            ApplicationUserId = user, Email = "x@example.test", Name = "x", PhoneNumber = "0", StreetAddress = "", City = "Dubai",
            OrderDate = DateTime.UtcNow, OrderTotal = 100, PaymentMethod = PaymentMethods.Geidea,
            PaymentStatus = PaymentStatuses.Pending, OrderStatus = OrderStatuses.Pending
        };
        db.OrderHeaders.Add(order);
        await db.SaveChangesAsync();
        foreach (var (product, variant, quantity) in lines)
        {
            db.OrderDetails.Add(new OrderDetail
            {
                OrderHeaderId = order.Id, ProductId = product, ProductVariantId = variant, Count = quantity, Price = 50
            });
            await db.SaveChangesAsync();
        }

        return order.Id;
    }

    private async Task<bool> TryReserveAsync(int order)
    {
        await using var db = _fixture.CreateContext();
        try
        {
            await ReserveAsync(db, order, []);
            return true;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    private async Task ReserveAsync(AppDbContext db, int order, IReadOnlyList<int> own) =>
        await Inventory(db).ReserveStockForOrderAsync(
            order, await db.OrderDetails.AsNoTracking().Where(d => d.OrderHeaderId == order).OrderBy(d => d.Id).ToListAsync(), own);

    private async Task PayAsync(int order)
    {
        await using var db = _fixture.CreateContext();
        await Payments(db).MarkPaidAndFulfillAsync(
            await db.OrderHeaders.SingleAsync(o => o.Id == order), null, null, CancellationToken.None);
    }

    private async Task ExpireAsync(int order)
    {
        await using var db = _fixture.CreateContext();
        await Payments(db).CancelUnpaidOrderAsync(
            await db.OrderHeaders.SingleAsync(o => o.Id == order), CancellationToken.None, "test: expired");
    }

    private async Task<bool?> HoldsStockAsync(int order)
    {
        await using var db = _fixture.CreateContext();
        return await db.OrderHeaders.Where(o => o.Id == order).Select(o => o.StockTaken).SingleAsync();
    }

    private async Task<int> StockAsync(int product, LocalDbFixture? fixture = null)
    {
        await using var db = (fixture ?? _fixture).CreateContext();
        return await db.Products.Where(p => p.Id == product).Select(p => p.StockQuantity).SingleAsync();
    }

    private async Task<string> VariantStockAsync(int product)
    {
        await using var db = _fixture.CreateContext();
        return string.Join(", ", await db.Set<ProductVariant>()
            .Where(v => v.ProductId == product).OrderBy(v => v.Id).Select(v => v.StockQuantity).ToListAsync());
    }

    private OwnStockHolds Holds(AppDbContext db) => new(db, _guestCarts);

    private InventoryService Inventory(AppDbContext db) => new(
        db, new Clock(), NoOp<IAdminNotificationService>.Create(), NoOp<IStockNotificationFulfillmentService>.Create(),
        Holds(db), NullLogger<InventoryService>.Instance);

    private static AdminProductVariantService Variants(AppDbContext db) =>
        new(db, new Clock(), NoOp<IStockNotificationFulfillmentService>.Create(), null!);

    private static AdminProductService Products(AppDbContext db) =>
        new(db, null!, Variants(db), NoOp<IStockNotificationFulfillmentService>.Create());

    private PaymentService Payments(AppDbContext db) => new(
        db, NoOp<ICartService>.Create(), Inventory(db), new PromoCodeService(db, new Clock()), new Clock(),
        MsOptions.Create(new GeideaSettings()), MsOptions.Create(new TamaraSettings()), MsOptions.Create(new TappySettings()),
        MsOptions.Create(new AppUrlOptions()), MsOptions.Create(new PaymentVerificationOptions()),
        NoOp<IOrderNotificationService>.Create(), NullLogger<PaymentService>.Instance, NoOp<IOrderAccessTokenService>.Create(),
        NoOp<IAdminNotificationService>.Create());

    private sealed class Clock : IDateTimeProvider
    {
        public DateTime Now => DateTime.UtcNow;
        public DateTime UtcNow => DateTime.UtcNow;
    }
}
