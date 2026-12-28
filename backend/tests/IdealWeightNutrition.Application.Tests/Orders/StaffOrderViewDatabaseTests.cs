using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Application.Tests.Payments;
using IdealWeightNutrition.Contracts.Admin;
using IdealWeightNutrition.Contracts.Orders;
using IdealWeightNutrition.Domain.Catalogue;
using IdealWeightNutrition.Domain.Checkout;
using IdealWeightNutrition.Domain.Constants;
using IdealWeightNutrition.Domain.Promotions;
using IdealWeightNutrition.Domain.Returns;
using IdealWeightNutrition.Infrastructure.Options;
using IdealWeightNutrition.Infrastructure.Persistence;
using IdealWeightNutrition.Infrastructure.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace IdealWeightNutrition.Application.Tests.Orders;

/// <summary>What staff see: order counts, filters, today's revenue and the names of order lines.</summary>
[Trait("Category", "Database")]
public sealed class StaffOrderViewDatabaseTests : IClassFixture<LocalDbFixture>
{
    private static readonly DateTime Now = new(2026, 12, 20, 14, 0, 0);

    private static readonly string?[] AllStatuses =
    [
        null, "", OrderStatuses.Pending, OrderStatuses.Approved, OrderStatuses.Paid, OrderStatuses.Processing,
        OrderStatuses.PreparingShipping, OrderStatuses.Shipped, OrderStatuses.OutForDelivery, OrderStatuses.Delivered,
        OrderStatuses.Cancelled, OrderStatuses.Refunded, OrderStatuses.PartiallyRefunded, OrderStatuses.Returned,
        OrderStatuses.ReturnApproved, OrderStatuses.ReturnRequested
    ];

    private static readonly string?[] AllPayments =
    [
        null, "", PaymentStatuses.Pending, PaymentStatuses.Paid, PaymentStatuses.DelayedPayment, PaymentStatuses.Authorized,
        PaymentStatuses.Cancelled, PaymentStatuses.Rejected, PaymentStatuses.Refunded, PaymentStatuses.PartiallyRefunded
    ];

    private readonly LocalDbFixture _fixture;

    public StaffOrderViewDatabaseTests(LocalDbFixture fixture) => _fixture = fixture;

    // ---- ADM-07

    [Fact]
    public async Task Ready_to_process_is_the_same_rule_as_the_start_processing_button()
    {
        await using var db = _fixture.CreateContext();
        string?[] methods = [null, PaymentMethods.Cod, PaymentMethods.Geidea, PaymentMethods.Tabby, PaymentMethods.Tamara];
        var orders = (
            from status in AllStatuses
            from payment in AllPayments
            from method in methods
            select Order(status, payment, method)).ToList();
        db.OrderHeaders.AddRange(orders);

        // Refunds only change the answer for orders that were paid: part, all, or a refund not finished yet.
        var part = Order(OrderStatuses.Paid, PaymentStatuses.PartiallyRefunded, PaymentMethods.Geidea);
        var all = Order(OrderStatuses.Paid, PaymentStatuses.PartiallyRefunded, PaymentMethods.Geidea);
        var unclear = Order(OrderStatuses.Paid, PaymentStatuses.Paid, PaymentMethods.Geidea);
        var failed = Order(OrderStatuses.Paid, PaymentStatuses.Paid, PaymentMethods.Geidea);
        db.OrderHeaders.AddRange(part, all, unclear, failed);
        await db.SaveChangesAsync();
        db.OrderRefunds.AddRange(
            Refund(part, 40, OrderRefundStatuses.Succeeded),
            Refund(all, 60, OrderRefundStatuses.Succeeded),
            Refund(all, 40, OrderRefundStatuses.Succeeded),
            Refund(unclear, 10, OrderRefundStatuses.NeedsCheck),
            Refund(failed, 10, OrderRefundStatuses.Failed));
        await db.SaveChangesAsync();
        orders.AddRange([part, all, unclear, failed]);

        var ready = (await db.ReadyToProcess().Select(o => o.Id).ToListAsync()).ToHashSet();

        var service = Refunds(db);
        foreach (var order in orders)
        {
            var state = (await service.GetSummaryAsync(order, default)).StateOf(order);
            var expected = order.OrderStatus != OrderStatuses.PreparingShipping
                && OrderRules.BlockReason(OrderActions.StartProcessing, state) is null;
            Assert.True(
                expected == ready.Contains(order.Id),
                $"{order.OrderStatus ?? "null"} / {order.PaymentStatus ?? "null"} / {order.PaymentMethod ?? "null"}: expected {expected}");
        }
        Assert.Contains(part.Id, ready);
        Assert.Contains(failed.Id, ready);
        Assert.DoesNotContain(all.Id, ready);
        Assert.DoesNotContain(unclear.Id, ready);
    }

    // ---- ADM-11

    [Fact]
    public async Task Every_tab_lists_as_many_orders_as_it_counts()
    {
        await using var db = _fixture.CreateContext();
        db.OrderHeaders.AddRange(AllStatuses.Select(s => Order(s, PaymentStatuses.Paid, PaymentMethods.Geidea)));
        await db.SaveChangesAsync();

        var stats = await Orders(db).GetStatisticsAsync();
        var dashboard = await new AdminDashboardService(db, Clock).GetDashboardAsync();
        var tabs = new (string Filter, int Count, int OnDashboard)[]
        {
            (OrderStatuses.Pending, stats.Pending, dashboard.OrdersPending),
            (OrderStatuses.Paid, stats.Approved, dashboard.OrdersApproved),
            (OrderStatuses.Processing, stats.Processing, dashboard.OrdersProcessing),
            (OrderStatuses.Shipped, stats.Shipped, dashboard.OrdersShipped),
            (OrderStatuses.Delivered, stats.Delivered, dashboard.OrdersDelivered),
            (OrderStatuses.Cancelled, stats.Cancelled, dashboard.OrdersCancelled),
            (OrderStatuses.Returned, stats.Returned, dashboard.OrdersReturned),
        };
        foreach (var (filter, count, onDashboard) in tabs)
        {
            Assert.True(count > 0, filter);
            Assert.Equal(count, await CountAsync(db, new AdminOrderQuery { Status = filter }));
            Assert.Equal(count, onDashboard);
        }

        // Every order sits under exactly one status tab.
        Assert.Equal(stats.All, tabs.Sum(t => t.Count));
        Assert.Equal(stats.All, await CountAsync(db, new AdminOrderQuery()));
        Assert.Equal(stats.ReadyToProcess, await CountAsync(db, new AdminOrderQuery { Status = "ReadyToProcess" }));
        Assert.Equal(stats.ReadyToProcess, dashboard.OrdersReadyToProcess);

        // A link to a status that has no tab of its own still finds exactly that status.
        var onTheWay = await Orders(db).ListOrdersAsync(new AdminOrderQuery { Status = OrderStatuses.OutForDelivery, PageSize = 100 });
        Assert.NotEmpty(onTheWay.Items);
        Assert.All(onTheWay.Items, o => Assert.Equal(OrderStatuses.OutForDelivery, o.OrderStatus));
    }

    [Fact]
    public async Task The_payment_filter_finds_orders_without_a_payment_status_as_pending()
    {
        await using var db = _fixture.CreateContext();
        var name = Guid.NewGuid().ToString("N");
        db.OrderHeaders.AddRange(AllPayments.Select(p => Order(OrderStatuses.Pending, p, PaymentMethods.Cod, name)));
        await db.SaveChangesAsync();

        Assert.Equal(3, await CountAsync(db, new AdminOrderQuery { Search = name, PaymentStatus = PaymentStatuses.Pending }));
        foreach (var payment in AllPayments.Where(p => !string.IsNullOrEmpty(p) && p != PaymentStatuses.Pending))
            Assert.Equal(1, await CountAsync(db, new AdminOrderQuery { Search = name, PaymentStatus = payment }));
    }

    // ---- ADM-06

    [Fact]
    public async Task Revenue_today_is_the_money_received_today_minus_refunds()
    {
        await using var db = _fixture.CreateContext();
        var before = await RevenueAsync(db);

        // Placed today, but no money came in.
        db.OrderHeaders.AddRange(
            Order(OrderStatuses.Pending, PaymentStatuses.Pending, PaymentMethods.Cod),
            Order(OrderStatuses.Pending, PaymentStatuses.Pending, PaymentMethods.Geidea),
            Order(OrderStatuses.Cancelled, PaymentStatuses.Rejected, PaymentMethods.Geidea, paidAt: Now),
            Order(OrderStatuses.Cancelled, PaymentStatuses.Cancelled, PaymentMethods.Tabby, paidAt: Now),
            Order(OrderStatuses.Paid, PaymentStatuses.DelayedPayment, PaymentMethods.Cod),
            Order(OrderStatuses.Paid, PaymentStatuses.Paid, PaymentMethods.Geidea, paidAt: Now.AddDays(-1)));
        await db.SaveChangesAsync();
        Assert.Equal(before, await RevenueAsync(db));

        db.OrderHeaders.Add(Order(OrderStatuses.Paid, PaymentStatuses.Paid, PaymentMethods.Geidea, paidAt: Now));
        await db.SaveChangesAsync();
        Assert.Equal(before + 100, await RevenueAsync(db));

        // Money given back today counts today, also for an order that was paid last week.
        var old = Order(OrderStatuses.Delivered, PaymentStatuses.PartiallyRefunded, PaymentMethods.Geidea, paidAt: Now.AddDays(-7));
        db.OrderHeaders.Add(old);
        await db.SaveChangesAsync();
        db.OrderRefunds.AddRange(
            Refund(old, 30, OrderRefundStatuses.Succeeded, Now),
            Refund(old, 20, OrderRefundStatuses.Succeeded, Now.AddDays(-1)),
            Refund(old, 25, OrderRefundStatuses.Failed, Now));
        await db.SaveChangesAsync();
        Assert.Equal(before + 70, await RevenueAsync(db));

        // Paid and fully refunded on the same day comes to nothing.
        var undone = Order(OrderStatuses.Refunded, PaymentStatuses.Refunded, PaymentMethods.Geidea, paidAt: Now);
        db.OrderHeaders.Add(undone);
        await db.SaveChangesAsync();
        db.OrderRefunds.Add(Refund(undone, 100, OrderRefundStatuses.Succeeded, Now));
        await db.SaveChangesAsync();
        Assert.Equal(before + 70, await RevenueAsync(db));
    }

    [Fact]
    public async Task Cash_counts_as_revenue_on_the_day_it_is_collected()
    {
        await using var db = _fixture.CreateContext();
        var delivered = Order(OrderStatuses.Shipped, PaymentStatuses.Pending, PaymentMethods.Cod);
        var collectedLater = Order(OrderStatuses.Delivered, PaymentStatuses.Pending, PaymentMethods.Cod);
        var forced = Order(OrderStatuses.Processing, PaymentStatuses.Pending, PaymentMethods.Cod);
        foreach (var order in new[] { delivered, collectedLater, forced })
            order.OrderDate = Now.AddDays(-3);
        db.OrderHeaders.AddRange(delivered, collectedLater, forced);
        await db.SaveChangesAsync();
        var before = await RevenueAsync(db);

        await Actions(db).MarkDeliveredAsync(delivered.Id, new DeliverOrderRequest());
        Assert.Equal(before + 100, await RevenueAsync(db));
        await Actions(db).CollectCashAsync(collectedLater.Id);
        Assert.Equal(before + 200, await RevenueAsync(db));
        await Actions(db).ForceCompleteAsync(forced.Id, new ForceOrderActionRequest());
        Assert.Equal(before + 300, await RevenueAsync(db));
    }

    // ---- ADM-01

    [Fact]
    public async Task Orders_returns_invoices_and_emails_name_the_variant_and_the_combo_contents()
    {
        await using var db = _fixture.CreateContext();
        var whey = Product("Whey <Gold>");
        var bar = Product("Protein bar");
        var shaker = Product("Shaker");
        whey.TitleAr = "بروتين";
        db.Products.AddRange(whey, bar, shaker);
        await db.SaveChangesAsync();
        var variant = await VariantAsync(db, whey, ("Size", "الحجم", "2 kg", "٢ كجم", 2), ("Flavour", "النكهة", "Chocolate", "", 1));
        var skuOnly = new ProductVariant { ProductId = shaker.Id, Price = 1, Sku = "SHK-1" };
        db.Add(skuOnly);
        var combo = new ComboOffer
        {
            Name = "Starter pack", NameAr = "باقة البداية", ComboPrice = 200, StartDate = Now, EndDate = Now,
            Items =
            {
                new ComboOfferItem { ProductId = bar.Id, Quantity = 6, DisplayOrder = 2 },
                new ComboOfferItem { ProductId = whey.Id, ProductVariantId = variant, Quantity = 1, DisplayOrder = 1 },
                new ComboOfferItem { ProductId = shaker.Id, Quantity = 1, IsDeleted = true }
            }
        };
        db.Add(combo);
        await db.SaveChangesAsync();

        var order = Order(OrderStatuses.Delivered, PaymentStatuses.Paid, PaymentMethods.Geidea);
        order.Email = "guest@example.test";
        order.Details.Add(new OrderDetail { ProductId = whey.Id, ProductVariantId = variant, Count = 1, Price = 100 });
        order.Details.Add(new OrderDetail { ProductId = whey.Id, ProductVariantId = variant, ComboOfferId = combo.Id, Count = 2, Price = 200, StockShort = 1 });
        order.Details.Add(new OrderDetail { ProductId = shaker.Id, ProductVariantId = skuOnly.Id, Count = 1, Price = 10 });
        order.Details.Add(new OrderDetail { ProductId = bar.Id, Count = 1, Price = 10 });
        db.OrderHeaders.Add(order);
        await db.SaveChangesAsync();
        var lines = order.Details.OrderBy(d => d.Id).ToList();
        var ret = new ReturnRequest
        {
            OrderHeaderId = order.Id, Reason = "x", Status = ReturnStatuses.Pending, RequestDate = Now,
            Items = { new ReturnRequestItem { OrderDetailId = lines[1].Id, Quantity = 1, ReturnPrice = 200 } }
        };
        db.ReturnRequests.Add(ret);
        await db.SaveChangesAsync();

        var items = (await Orders(db).GetOrderAsync(order.Id, isAdmin: true))!.Items.OrderBy(i => i.OrderDetailId).ToList();
        Assert.Equal(("Whey <Gold>", "بروتين"), (items[0].Title, items[0].TitleAr));
        Assert.Null(items[3].TitleAr);
        Assert.Equal("Flavour: Chocolate / Size: 2 kg", items[0].VariantName);
        Assert.Equal("النكهة: Chocolate / الحجم: ٢ كجم", items[0].VariantNameAr);
        Assert.Null(items[0].ComboName);
        Assert.Empty(items[0].Contents);
        Assert.Equal(("Starter pack", "باقة البداية"), (items[1].ComboName, items[1].ComboNameAr));
        Assert.Equal(
            [("Whey <Gold>", "Flavour: Chocolate / Size: 2 kg", 1), ("Protein bar", null, 6)],
            items[1].Contents.Select(c => (c.Title, c.VariantName, c.Quantity)));
        Assert.Equal("SHK-1", items[2].VariantName);
        Assert.Null(items[3].VariantName);

        var returned = (await Returns(db).GetAdminReturnAsync(ret.Id))!.Items.Single();
        Assert.Equal("Starter pack", returned.ComboName);
        Assert.Equal(2, returned.Contents.Count);

        var email = new CapturedEmail();
        await Notifications(db, email).AnnounceOrderAsync(order.Id);
        Assert.Contains("Whey &lt;Gold&gt; (Flavour: Chocolate / Size: 2 kg)", email.Body);
        Assert.Contains("Starter pack", email.Body);
        Assert.Contains("Each contains: 1 x Whey &lt;Gold&gt; (Flavour: Chocolate / Size: 2 kg), 6 x Protein bar", email.Body);
        Assert.True(email.Attachment is { Length: > 0 });
    }

    // ---- PAY-24

    [Theory]
    [InlineData(OrderStatuses.Cancelled, PaymentStatuses.Cancelled, PaymentMethods.Geidea, "Cancelled", false)]
    [InlineData(OrderStatuses.Pending, PaymentStatuses.Pending, PaymentMethods.Tabby, "Waiting for payment", false)]
    [InlineData(OrderStatuses.Pending, PaymentStatuses.Pending, PaymentMethods.Cod, "Pending", true)]
    [InlineData(OrderStatuses.PreparingShipping, PaymentStatuses.Paid, PaymentMethods.Geidea, "Preparing shipment", true)]
    [InlineData(OrderStatuses.Refunded, PaymentStatuses.Refunded, PaymentMethods.Geidea, "Refunded", true)]
    public async Task A_link_that_is_sent_again_says_what_the_order_is_now(
        string status, string payment, string method, string says, bool withInvoice)
    {
        await using var db = _fixture.CreateContext();
        var order = Order(status, payment, method);
        order.Email = "guest@example.test";
        db.OrderHeaders.Add(order);
        await db.SaveChangesAsync();
        var email = new CapturedEmail();
        var bell = NoOp<IInAppNotificationService>.Create();

        await Notifications(db, email, bell).SendOrderLinkAsync(order.Id);

        Assert.Equal($"Your order #{order.Id} - Ideal Weight", email.Subject);
        Assert.Contains($"· {says}</p>", email.Body);
        Assert.Contains("Here is the link to your order", email.Body);
        Assert.DoesNotContain("Thank you", email.Body);
        Assert.Equal(withInvoice, email.Attachment is { Length: > 0 });
        Assert.Equal(withInvoice, email.Body.Contains("invoice is attached"));
        Assert.Empty(NoOp<IInAppNotificationService>.Calls(bell));
    }

    [Fact]
    public async Task A_new_order_is_told_to_staff_and_confirmed_to_the_customer()
    {
        await using var db = _fixture.CreateContext();
        var order = Order(OrderStatuses.Paid, PaymentStatuses.Paid, PaymentMethods.Geidea);
        db.OrderHeaders.Add(order);
        await db.SaveChangesAsync();
        var email = new CapturedEmail();
        var bell = NoOp<IInAppNotificationService>.Create();

        // Staff hear about an order without an email address too.
        await Notifications(db, email, bell).AnnounceOrderAsync(order.Id);
        Assert.Equal("New Order Received", Assert.Single(NoOp<IInAppNotificationService>.Calls(bell)).Args[0]);
        Assert.Equal("", email.Subject);

        order.Email = "guest@example.test";
        await db.SaveChangesAsync();
        await Notifications(db, email, bell).AnnounceOrderAsync(order.Id);
        Assert.Equal($"Order Confirmation #{order.Id} - Ideal Weight", email.Subject);
        Assert.Contains("Thank you for your order", email.Body);

        // An order that does not exist, or a mail server that is down, stops nothing.
        await Notifications(db, email, bell).AnnounceOrderAsync(int.MaxValue);
        await Notifications(db, null!, bell).AnnounceOrderAsync(order.Id);
    }

    // ---- helpers

    private static IDateTimeProvider Clock { get; } = new FixedClock();

    private static OrderHeader Order(string? status, string? payment, string? method, string? name = null, DateTime? paidAt = null) => new()
    {
        Name = name ?? "Test", PhoneNumber = "0", StreetAddress = "", City = "Dubai", OrderDate = Now, OrderTotal = 100,
        OrderSubtotal = 100, OrderStatus = status, PaymentStatus = payment, PaymentMethod = method, PaymentDate = paidAt ?? default
    };

    private static OrderRefund Refund(OrderHeader order, decimal amount, string status, DateTime? completedAt = null) =>
        new() { OrderHeaderId = order.Id, Amount = amount, Status = status, CreatedAt = Now, CompletedAt = completedAt };

    private static Product Product(string title)
    {
        var tag = Guid.NewGuid().ToString("N")[..8];
        return new Product { Title = title, Description = "", Category = new Category { Name = tag }, Brand = new Brand { Name = tag } };
    }

    private static async Task<int> VariantAsync(
        AppDbContext db, Product product, params (string Name, string NameAr, string Value, string ValueAr, int Order)[] options)
    {
        var variant = new ProductVariant { ProductId = product.Id, Price = 1 };
        foreach (var (name, nameAr, value, valueAr, order) in options)
        {
            var option = new ProductOption { ProductId = product.Id, Name = name, NameAr = nameAr, DisplayOrder = order };
            db.Add(option);
            await db.SaveChangesAsync();
            var optionValue = new ProductOptionValue { ProductOptionId = option.Id, Value = value, ValueAr = valueAr };
            db.Add(optionValue);
            await db.SaveChangesAsync();
            variant.VariantOptionValues.Add(new ProductVariantOptionValue { ProductOptionValueId = optionValue.Id });
        }
        db.Add(variant);
        await db.SaveChangesAsync();
        return variant.Id;
    }

    private static async Task<int> CountAsync(AppDbContext db, AdminOrderQuery query) =>
        (await Orders(db).ListOrdersAsync(query)).TotalCount;

    private static async Task<decimal> RevenueAsync(AppDbContext db)
    {
        AdminDashboardDto dashboard = await new AdminDashboardService(db, Clock).GetDashboardAsync();
        return dashboard.RevenueToday;
    }

    private static InventoryService Inventory(AppDbContext db) =>
        new(db, Clock, NoOp<IAdminNotificationService>.Create(), NoOp<IStockNotificationFulfillmentService>.Create(),
            null!, NullLogger<InventoryService>.Instance);

    private static OrderAuditTrail Audit(AppDbContext db) => new(db, Clock, new HttpContextAccessor());

    private static OrderReversal Reversal(AppDbContext db) =>
        new(Inventory(db), new PromoCodeService(db, Clock), Audit(db), NullLogger<OrderReversal>.Instance);

    private static OrderRefundService Refunds(AppDbContext db) =>
        new(db, Clock, NoOp<IOrderGateway>.Create(), Reversal(db), Audit(db), NullLogger<OrderRefundService>.Instance);

    private static AdminOrderService Orders(AppDbContext db) => new(db, NoOp<IOrderGateway>.Create(), Refunds(db));

    private static AdminOrderActionService Actions(AppDbContext db) =>
        new(db, Clock, NoOp<IPaymentService>.Create(), NoOp<IOrderNotificationService>.Create(), Inventory(db),
            new PromoCodeService(db, Clock), NoOp<IOrderGateway>.Create(), Refunds(db), Reversal(db), Audit(db),
            NullLogger<AdminOrderActionService>.Instance);

    private static ReturnService Returns(AppDbContext db) =>
        new(db, Clock, Inventory(db), NoOp<IEmailService>.Create(), NoOp<IAdminNotificationService>.Create(),
            NoOp<IOrderAccessTokenService>.Create(), Refunds(db), Audit(db), NullLogger<ReturnService>.Instance);

    private static OrderNotificationService Notifications(AppDbContext db, IEmailService email, IInAppNotificationService? bell = null) =>
        new(db, email, bell ?? NoOp<IInAppNotificationService>.Create(), null!, new ConfigurationBuilder().Build(),
            NullLogger<OrderNotificationService>.Instance, NoOp<IOrderAccessTokenService>.Create(),
            Microsoft.Extensions.Options.Options.Create(new AppUrlOptions { FrontendBaseUrl = "https://shop.example.test" }));

    private sealed class FixedClock : IDateTimeProvider
    {
        DateTime IDateTimeProvider.Now => Now;
        public DateTime UtcNow => Now;
    }

    private sealed class CapturedEmail : IEmailService
    {
        public string Subject { get; private set; } = "";
        public string Body { get; private set; } = "";
        public byte[]? Attachment { get; private set; }

        public Task SendAsync(string to, string subject, string htmlBody, CancellationToken cancellationToken = default)
        {
            (Subject, Body) = (subject, htmlBody);
            return Task.CompletedTask;
        }

        public Task SendWithAttachmentAsync(
            string to, string subject, string htmlBody, byte[] attachment, string fileName, CancellationToken cancellationToken = default)
        {
            Attachment = attachment;
            return SendAsync(to, subject, htmlBody, cancellationToken);
        }
    }
}
