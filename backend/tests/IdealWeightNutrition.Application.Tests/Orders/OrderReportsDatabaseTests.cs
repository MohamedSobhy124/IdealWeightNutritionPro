using System.Text;
using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Application.Tests.Payments;
using IdealWeightNutrition.Contracts.Orders;
using IdealWeightNutrition.Domain.Catalogue;
using IdealWeightNutrition.Domain.Checkout;
using IdealWeightNutrition.Domain.Constants;
using IdealWeightNutrition.Domain.Promotions;
using IdealWeightNutrition.Domain.Returns;
using IdealWeightNutrition.Infrastructure.Persistence;
using IdealWeightNutrition.Infrastructure.Services;
using IdealWeightNutrition.Utility;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace IdealWeightNutrition.Application.Tests.Orders;

/// <summary>PAY-22: the invoice, the order file and the profit file say the same about an order.</summary>
[Trait("Category", "Database")]
public sealed class OrderReportsDatabaseTests(LocalDbFixture fixture) : IClassFixture<LocalDbFixture>
{
    [Theory]
    [InlineData(200, 20, 195, 15, 171.43, 8.57)]
    [InlineData(200, 0, 200, 0, 190.48, 9.52)]
    [InlineData(50, 50, 25, 25, 0, 0)]
    [InlineData(99.99, 0, 114.99, 15, 95.23, 4.76)]
    public void The_amounts_of_an_order_add_up(double goods, double discount, double total, double delivery, double withoutVat, double vat)
    {
        var amounts = OrderAmounts.Of((decimal)total, (decimal)goods, (decimal)discount);

        Assert.Equal(((decimal)delivery, (decimal)vat), (amounts.Delivery, amounts.Vat));
        Assert.Equal((decimal)withoutVat, amounts.Paid - amounts.Vat);
        Assert.Equal(amounts.Total, amounts.Paid - amounts.Vat + amounts.Vat + amounts.Delivery);
    }

    [Fact]
    public async Task The_order_file_has_the_same_vat_as_the_invoice()
    {
        var tag = Tag();
        await using var db = fixture.CreateContext();
        var product = await ProductAsync(db, tag, price: 100, cost: 60);
        var withCode = Order(tag, goods: 200, discount: 20, delivery: 15);
        withCode.Details.Add(new OrderDetail { ProductId = product, Count = 2, Price = 100 });
        // A very old order: the amount of its goods was not stored, but its lines have it.
        var old = Order(tag, goods: 100, discount: null, delivery: 10);
        old.OrderSubtotal = null;
        old.Details.Add(new OrderDetail { ProductId = product, Count = 1, Price = 100 });
        db.OrderHeaders.AddRange(withCode, old);
        await db.SaveChangesAsync();

        var rows = Rows(await Orders(db).ExportCsvAsync(new AdminOrderQuery { Search = tag }));

        Assert.EndsWith("Total Without VAT,VAT Amount,Total Inc VAT,Total(include delivery),Order Status,Payment Status,Promo Discount,Delivery", rows[0]);
        Assert.StartsWith($"{old.Id},", rows[1]);
        Assert.Contains(",95.24,4.76,100.00,110.00,", rows[1]);
        Assert.EndsWith(",0.00,10.00", rows[1]);
        Assert.Contains(",171.43,8.57,180.00,195.00,", rows[2]);
        Assert.EndsWith(",20.00,15.00", rows[2]);
    }

    [Fact]
    public async Task Staff_cannot_shrink_an_order_below_its_delivery_charge()
    {
        await using var db = fixture.CreateContext();
        var product = await ProductAsync(db, Tag(), price: 100, cost: null);
        var order = Order(Tag(), goods: 100, discount: 60, delivery: 15);
        order.PaymentMethod = PaymentMethods.Cod;
        order.OrderStatus = OrderStatuses.Pending;
        order.PaymentStatus = PaymentStatuses.Pending;
        order.Details.Add(new OrderDetail { ProductId = product, Count = 2, Price = 50 });
        db.OrderHeaders.Add(order);
        await db.SaveChangesAsync();

        await Actions(db).UpdateOrderLineAsync(
            order.Id, new UpdateOrderLineRequest { OrderDetailId = order.Details.Single().Id, Quantity = 1, UnitPrice = 50 }, isAdmin: true);

        await using var check = fixture.CreateContext();
        var saved = await check.OrderHeaders.SingleAsync(o => o.Id == order.Id);
        Assert.Equal((50m, 50m, 15m), (saved.OrderSubtotal, saved.DiscountAmount, saved.OrderTotal));
    }

    [Fact]
    public async Task The_profit_file_counts_what_customers_really_paid()
    {
        await using var own = await OwnDatabaseAsync();
        await using var db = own.CreateContext();
        var whey = await ProductAsync(db, "Whey", price: 100, cost: 60);
        var bar = await ProductAsync(db, "Bar", price: 50, cost: 20);
        var shaker = await ProductAsync(db, "Shaker", price: 30, cost: null);

        // 200 of whey less a code of 20, and a shaker nobody entered a cost for.
        var plain = Order("a", goods: 230, discount: 20, delivery: 15);
        plain.Details.Add(new OrderDetail { ProductId = whey, Count = 2, Price = 100, PromoCodeDiscountAmount = 20 });
        plain.Details.Add(new OrderDetail { ProductId = shaker, Count = 1, Price = 30, PromoCodeDiscountAmount = 0 });

        // Two combos of 1 whey and 2 bars for 150: whey and bars are worth 100 each, so 75 each.
        var combo = new ComboOffer
        {
            Name = "Pack", ComboPrice = 150,
            Items = [new ComboOfferItem { ProductId = whey, Quantity = 1 }, new ComboOfferItem { ProductId = bar, Quantity = 2 }]
        };
        db.ComboOffers.Add(combo);
        await db.SaveChangesAsync();
        var packs = Order("b", goods: 300, discount: null, delivery: 0);
        packs.Details.Add(new OrderDetail { ProductId = whey, ComboOfferId = combo.Id, Count = 2, Price = 150 });

        // Three bars, one of them returned, then 10 given back as a gesture.
        var returned = Order("c", goods: 150, discount: null, delivery: 0);
        returned.PaymentStatus = PaymentStatuses.PartiallyRefunded;
        returned.Details.Add(new OrderDetail { ProductId = bar, Count = 3, Price = 50 });

        var unpaid = Order("d", goods: 100, discount: null, delivery: 0);
        unpaid.PaymentStatus = PaymentStatuses.Pending;
        unpaid.Details.Add(new OrderDetail { ProductId = whey, Count = 1, Price = 100 });

        // Paid after staff had cancelled it: the money goes back, so nothing was sold (PAY-32).
        var late = Order("e", goods: 100, discount: null, delivery: 0);
        late.OrderStatus = OrderStatuses.Cancelled;
        late.Details.Add(new OrderDetail { ProductId = whey, Count = 1, Price = 100 });
        db.OrderHeaders.AddRange(plain, packs, returned, unpaid, late);
        await db.SaveChangesAsync();
        var request = new ReturnRequest
        {
            OrderHeaderId = returned.Id, Reason = "x", Status = ReturnStatuses.Completed, RequestDate = Now,
            Items = [new ReturnRequestItem { OrderDetailId = returned.Details.Single().Id, Quantity = 1, ReturnPrice = 50 }]
        };
        db.ReturnRequests.Add(request);
        await db.SaveChangesAsync();
        db.OrderRefunds.AddRange(
            new OrderRefund { OrderHeaderId = returned.Id, ReturnRequestId = request.Id, Amount = 50, Status = OrderRefundStatuses.Succeeded, CreatedAt = Now },
            new OrderRefund { OrderHeaderId = returned.Id, Amount = 10, Status = OrderRefundStatuses.Succeeded, CreatedAt = Now },
            new OrderRefund { OrderHeaderId = returned.Id, Amount = 99, Status = OrderRefundStatuses.Failed, CreatedAt = Now });
        await db.SaveChangesAsync();

        var rows = Rows(await Orders(db).ExportProductProfitsCsvAsync(Now, Now));

        // Whey: 180 + 150 for 4 units that cost 240. Bars: 150 + 150 - 60 for 6 units that cost 120.
        Assert.Equal($"{bar},\"Bar\",\"\",20.00,6,240.00,120.00,120.00,40.00,20.00,50.00,2,0.00,60.00", rows[1]);
        Assert.Equal($"{whey},\"Whey\",\"\",60.00,4,330.00,240.00,90.00,82.50,22.50,27.27,2,20.00,0.00", rows[2]);
        Assert.Equal($"{shaker},\"Shaker\",\"\",,1,30.00,,,30.00,,,1,0.00,0.00", rows[3]);
        var summary = rows.SkipWhile(r => r != "SUMMARY").ToList();
        Assert.Contains("\"Total Revenue\",600.00", summary);
        Assert.Contains("\"Total Cost\",360.00", summary);
        Assert.Contains("\"Total Profit\",210.00", summary);
        Assert.Contains("\"Total Orders\",3", summary);
        Assert.Contains("\"VAT Inside Total Revenue\",28.57", summary);
        Assert.Contains("\"Products Without A Store Cost (not in the profit)\",1", summary);
        Assert.Contains("\"Revenue Of Products Without A Store Cost\",30.00", summary);

        // A period without orders is a file without products.
        Assert.Equal(string.Empty, Rows(await Orders(db).ExportProductProfitsCsvAsync(Now.AddDays(1), null))[1]);
    }

    [Fact]
    public void An_invoice_can_be_made_with_and_without_a_code()
    {
        var invoices = new InvoiceService(new ConfigurationBuilder().Build());
        var lines = new List<InvoiceLine> { new() { Name = "Whey", Count = 2, Price = 100 } };

        var plain = invoices.GenerateInvoicePdf(new InvoiceOrder { Id = 1, Goods = 200, Vat = 9.52m, Total = 200 }, lines, null);
        var withCode = invoices.GenerateInvoicePdf(
            new InvoiceOrder { Id = 1, Goods = 200, Discount = 20, PromoCodeText = "SAVE", Vat = 8.57m, Delivery = 15, Total = 195 }, lines, null);

        Assert.True(plain.Length > 0 && withCode.Length > plain.Length);
    }

    // ---- helpers

    private static readonly DateTime Now = new(2026, 12, 20, 14, 0, 0);

    private static string Tag() => Guid.NewGuid().ToString("N")[..8];

    private static async Task<OwnDatabase> OwnDatabaseAsync()
    {
        var own = new OwnDatabase();
        await own.Fixture.InitializeAsync();
        return own;
    }

    private sealed class OwnDatabase : IAsyncDisposable
    {
        public LocalDbFixture Fixture { get; } = new();
        public AppDbContext CreateContext() => Fixture.CreateContext();
        public async ValueTask DisposeAsync() => await Fixture.DisposeAsync();
    }

    private static string[] Rows(byte[] csv) =>
        Encoding.UTF8.GetString(csv).TrimStart('\uFEFF').Split(Environment.NewLine);

    private static OrderHeader Order(string name, decimal goods, decimal? discount, decimal delivery) => new()
    {
        Name = name, PhoneNumber = "0", StreetAddress = "", City = "Dubai", OrderDate = Now, OrderStatus = OrderStatuses.Delivered,
        PaymentStatus = PaymentStatuses.Paid, OrderSubtotal = goods, DiscountAmount = discount, OrderTotal = goods - (discount ?? 0) + delivery
    };

    private static async Task<int> ProductAsync(AppDbContext db, string title, decimal price, decimal? cost)
    {
        var product = new Product
        {
            Title = title, Description = "", Price = price, ListPrice = price, StoreCost = cost, StockQuantity = 50,
            Category = new Category { Name = Tag() }, Brand = new Brand { Name = Tag() }
        };
        db.Products.Add(product);
        await db.SaveChangesAsync();
        return product.Id;
    }

    private static AdminOrderService Orders(AppDbContext db) => new(db, null!, null!);

    private static AdminOrderActionService Actions(AppDbContext db)
    {
        var clock = NoOp<IDateTimeProvider>.Create();
        var audit = new OrderAuditTrail(db, clock, new Microsoft.AspNetCore.Http.HttpContextAccessor());
        var inventory = new InventoryService(
            db, clock, NoOp<IAdminNotificationService>.Create(), NoOp<IStockNotificationFulfillmentService>.Create(),
            null!, NullLogger<InventoryService>.Instance);
        var promos = new PromoCodeService(db, clock);
        var reversal = new OrderReversal(inventory, promos, audit, NullLogger<OrderReversal>.Instance);
        var refunds = new OrderRefundService(
            db, clock, NoOp<IOrderGateway>.Create(), reversal, audit, NullLogger<OrderRefundService>.Instance);
        return new AdminOrderActionService(
            db, clock, NoOp<IPaymentService>.Create(), NoOp<IOrderNotificationService>.Create(), inventory, promos,
            NoOp<IOrderGateway>.Create(), refunds, reversal, audit, NullLogger<AdminOrderActionService>.Instance);
    }
}
