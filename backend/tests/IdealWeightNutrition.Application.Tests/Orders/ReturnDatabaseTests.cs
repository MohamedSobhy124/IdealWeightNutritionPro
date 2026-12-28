using System.Reflection;
using IdealWeightNutrition.Api;
using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Application.Tests.Payments;
using IdealWeightNutrition.Contracts.Orders;
using IdealWeightNutrition.Contracts.Returns;
using IdealWeightNutrition.Domain.Catalogue;
using IdealWeightNutrition.Domain.Checkout;
using IdealWeightNutrition.Domain.Constants;
using IdealWeightNutrition.Domain.Returns;
using IdealWeightNutrition.Infrastructure.Persistence;
using IdealWeightNutrition.Infrastructure.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace IdealWeightNutrition.Application.Tests.Orders;

/// <summary>Return requests against a real database (PAY-11 to PAY-15).</summary>
[Trait("Category", "Database")]
public sealed class ReturnDatabaseTests : IClassFixture<LocalDbFixture>
{
    private const string Customer = "customer";

    private readonly LocalDbFixture _fixture;
    private readonly TestClock _clock = new();
    private readonly SendingGateway _gateway = new();
    private readonly ErrorLog _log = new();

    public ReturnDatabaseTests(LocalDbFixture fixture) => _fixture = fixture;

    // ---- PAY-11

    [Fact]
    public async Task The_same_line_sent_twice_counts_together()
    {
        var order = await SeedAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() => RequestAsync(order, (order.LineA, 2), (order.LineA, 2)));
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => RequestAsync(order, (order.LineA, int.MaxValue), (order.LineA, int.MaxValue)));
        await Assert.ThrowsAsync<InvalidOperationException>(() => RequestAsync(order, (order.LineA, 0)));
        Assert.Equal(OrderStatuses.Delivered, await StatusAsync(order));

        // Two rows are fine for two units, for example one opened and one not.
        var created = await RequestAsync(order, (order.LineA, 1), (order.LineA, 1));
        Assert.Equal(200, created.RefundAmount);
    }

    // ---- PAY-12

    [Fact]
    public async Task A_return_gives_back_what_was_paid_after_the_promo_discount()
    {
        // 2 x 100 + 1 x 50 less 25: ten percent off everything.
        var order = await SeedAsync(discount: 25);

        var created = await RequestAsync(order, (order.LineA, 1));

        Assert.Equal((90m, 10m), (created.RefundAmount, created.PromoDiscount));
    }

    [Fact]
    public async Task Goods_the_code_left_out_are_returned_at_their_full_price()
    {
        // The code took 10 off line B only.
        var order = await SeedAsync(discount: 10, shares: (null, 10m));
        var line = (await GetOrderAsync(order)).Items.Single(i => i.OrderDetailId == order.LineB);
        Assert.Equal(10, line.PromoDiscount);

        var created = await RequestAsync(order, (order.LineA, 2), (order.LineB, 1));
        Assert.Equal(240, created.RefundAmount);
        await using (var db = _fixture.CreateContext())
            await Returns(db).CancelReturnAsync(created.Id, new CancelReturnRequest());

        created = await RequestAsync(order, (order.LineA, 2));
        Assert.Equal((200m, null), (created.RefundAmount, created.PromoDiscount));
    }

    [Theory]
    [InlineData(10, new[] { 33.33, 33.33, 33.34 })]
    [InlineData(0.01, new[] { 5.0, 5.0 })]
    [InlineData(100, new[] { 0.0, 40.0, 60.0 })]
    [InlineData(500, new[] { 40.0, 60.0 })]
    public void Shares_add_up_and_never_pass_a_line(double discount, double[] amounts)
    {
        var lines = amounts.Select(a => (decimal)a).ToList();

        var shares = PromoShares.Split((decimal)discount, lines);

        Assert.Equal(Math.Min((decimal)discount, lines.Sum()), shares.Sum());
        Assert.All(shares.Zip(lines), p => Assert.InRange(p.First, 0, p.Second));
    }

    [Fact]
    public async Task A_return_opened_before_the_fix_is_completed_with_the_right_amount()
    {
        var order = await SeedAsync(discount: 25);
        var id = await ReceivedAsync(order, (order.LineA, 1));
        await using (var db = _fixture.CreateContext())
        {
            await db.ReturnRequests.Where(r => r.Id == id).ExecuteUpdateAsync(s => s.SetProperty(r => r.RefundAmount, 100m));
            Assert.Equal(90, (await Returns(db).GetAdminReturnAsync(id))!.RefundAmount);
        }

        await CompleteAsync(id);

        Assert.Equal([90m], _gateway.Sent);
    }

    // ---- PAY-13

    [Theory]
    [InlineData(OrderStatuses.Delivered)]
    [InlineData(OrderStatuses.OutForDelivery)]
    public async Task A_rejected_or_cancelled_return_gives_the_order_its_status_back(string status)
    {
        var order = await SeedAsync(status);
        await using var db = _fixture.CreateContext();

        var first = await RequestAsync(order, (order.LineA, 1));
        Assert.Equal(OrderStatuses.ReturnRequested, await StatusAsync(order));
        await Returns(db).RejectReturnAsync(first.Id, new RejectReturnRequest { RejectionReason = "opened" });
        Assert.Equal(status, await StatusAsync(order));

        // The customer can ask again.
        var second = await RequestAsync(order, (order.LineB, 1));
        await Returns(db).ApproveReturnAsync(second.Id, new ApproveReturnRequest());
        await Returns(db).CancelReturnAsync(second.Id, new CancelReturnRequest());
        Assert.Equal(status, await StatusAsync(order));

        Assert.Equal(
            ["Return Requested", "Return Rejected", "Return Requested", "Return Approved", "Return Cancelled"],
            await db.OrderAuditLogs.Where(l => l.OrderHeaderId == order.Id).OrderBy(l => l.Id).Select(l => l.Action).ToListAsync());
    }

    [Fact]
    public async Task Approving_and_rejecting_at_the_same_moment_does_one_of_them()
    {
        var order = await SeedAsync();
        var created = await RequestAsync(order, (order.LineA, 1));

        var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(i => Task.Run(async () =>
        {
            await using var db = _fixture.CreateContext();
            try
            {
                return (i % 2 == 0
                    ? await Returns(db).ApproveReturnAsync(created.Id, new ApproveReturnRequest())
                    : await Returns(db).RejectReturnAsync(created.Id, new RejectReturnRequest { RejectionReason = "x" })).Status;
            }
            catch (InvalidOperationException) { return null; }
        })));

        var done = Assert.Single(results, r => r is not null);
        Assert.Equal(done == ReturnStatuses.Approved ? OrderStatuses.ReturnApproved : OrderStatuses.Delivered, await StatusAsync(order));
    }

    // ---- PAY-14

    [Fact]
    public async Task Requests_sent_together_open_one_return()
    {
        var order = await SeedAsync();

        var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Task.Run(async () =>
        {
            try { await RequestAsync(order, (order.LineA, 1)); return true; }
            catch (InvalidOperationException) { return false; }
        })));

        Assert.Single(results, ok => ok);
        await using var db = _fixture.CreateContext();
        Assert.Equal(1, await db.ReturnRequests.CountAsync(r => r.OrderHeaderId == order.Id));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_window_starts_when_staff_mark_the_order_delivered(bool forced)
    {
        // Shipped three weeks ago, delivered today.
        var order = await SeedAsync(OrderStatuses.Shipped, shipped: _clock.Now.AddDays(-21));
        await using (var db = _fixture.CreateContext())
        {
            if (forced)
                await Actions(db).ForceCompleteAsync(order.Id, new ForceOrderActionRequest());
            else
                await Actions(db).MarkDeliveredAsync(order.Id, new DeliverOrderRequest());
        }

        var delivered = _clock.Now;
        var shown = await GetOrderAsync(order);
        Assert.True(shown.CanRequestReturn);
        Assert.Equal(delivered.AddDays(14), shown.ReturnDeadline!.Value, TimeSpan.FromSeconds(1));

        _clock.Now = delivered.AddDays(15);
        Assert.False((await GetOrderAsync(order)).CanRequestReturn);
        await Assert.ThrowsAsync<InvalidOperationException>(() => RequestAsync(order, (order.LineA, 1)));

        _clock.Now = delivered.AddDays(13);
        await RequestAsync(order, (order.LineA, 1));
    }

    // ---- PAY-15

    [Fact]
    public async Task A_return_stays_open_when_its_stock_cannot_be_restored_and_the_money_is_sent_once()
    {
        var order = await SeedAsync();
        var id = await ReceivedAsync(order, (order.LineA, 1));
        var stock = await StockAsync(order);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => CompleteAsync(id, DispatchProxy.Create<IInventoryService, FailingInventory>()));

        Assert.Contains("the money will not be sent twice", error.Message);
        Assert.Equal(1, _log.Errors);
        Assert.Equal(OrderStatuses.ReturnApproved, await StatusAsync(order));
        await using (var db = _fixture.CreateContext())
        {
            var shown = (await Returns(db).GetAdminReturnAsync(id))!;
            Assert.Equal((ReturnStatuses.Processing, 100m), (shown.Status, shown.RefundedAmount));
            await Assert.ThrowsAsync<InvalidOperationException>(() => Returns(db).CancelReturnAsync(id, new CancelReturnRequest()));
        }

        await CompleteAsync(id);

        Assert.Equal([100m], _gateway.Sent);
        Assert.Equal(stock + 1, await StockAsync(order));
        Assert.Equal(OrderStatuses.Returned, await StatusAsync(order));
    }

    // ---- 2026-12-return-window.sql

    [Fact]
    public async Task The_database_script_adds_the_delivery_date_and_frees_stuck_orders()
    {
        const string script = "backend/sql/2026-12-return-window.sql";
        var fixture = new LocalDbFixture();
        await fixture.InitializeAsync();
        try
        {
            await using var db = fixture.CreateContext();
            var day = new DateTime(2026, 3, 1);
            OrderHeader Order(string status, params (string? From, string To, int Day)[] history)
            {
                var order = new OrderHeader { OrderStatus = status };
                db.OrderHeaders.Add(order);
                db.SaveChanges();
                db.OrderAuditLogs.AddRange(history.Select(h => new OrderAuditLog
                {
                    OrderHeaderId = order.Id, Action = "x", OldOrderStatus = h.From, NewOrderStatus = h.To, ActionDate = day.AddDays(h.Day)
                }));
                return order;
            }

            void Return(OrderHeader order, params string[] statuses) => db.ReturnRequests.AddRange(
                statuses.Select(s => new ReturnRequest { OrderHeaderId = order.Id, Reason = "x", Status = s, RequestDate = day }));

            // Edited after the delivery, which writes "Delivered" again.
            var delivered = Order("Delivered", ("Shipped", "Delivered", 3), ("Delivered", "Delivered", 9));
            var unknown = Order("Delivered");
            var stuck = Order("ReturnRequested", ("Paid", "Shipped", 1));
            var stuckWithoutHistory = Order("ReturnRequested");
            var open = Order("ReturnRequested", ("Shipped", "Delivered", 2));
            Return(stuck, "Rejected");
            Return(stuckWithoutHistory, "Rejected");
            Return(open, "Rejected", "Pending");
            await db.SaveChangesAsync();
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE orderHeaders DROP COLUMN DeliveredDate");
            Assert.Contains(script, await DatabaseInitializer.FindMissingScriptsAsync(db, default));

            await DatabaseInitializer.EnsureReturnWindowAsync(db, NullLogger.Instance);
            await DatabaseInitializer.EnsureReturnWindowAsync(db, NullLogger.Instance);

            Assert.DoesNotContain(script, await DatabaseInitializer.FindMissingScriptsAsync(db, default));
            var after = await db.OrderHeaders.AsNoTracking().ToDictionaryAsync(o => o.Id);
            Assert.Equal(day.AddDays(3), after[delivered.Id].DeliveredDate);
            Assert.Null(after[unknown.Id].DeliveredDate);
            Assert.Equal(day.AddDays(2), after[open.Id].DeliveredDate);
            Assert.Equal(
                ["Shipped", "Delivered", "ReturnRequested"],
                new[] { stuck, stuckWithoutHistory, open }.Select(o => after[o.Id].OrderStatus));
        }
        finally
        {
            await fixture.DisposeAsync();
        }
    }

    // ---- helpers

    private sealed record Seeded(int Id, int ProductId, int LineA, int LineB, string User);

    /// <summary>Two of product A at 100 and one of B at 50, paid by card.</summary>
    private async Task<Seeded> SeedAsync(
        string status = OrderStatuses.Delivered,
        decimal? discount = null,
        (decimal?, decimal?) shares = default,
        DateTime? shipped = null)
    {
        await using var db = _fixture.CreateContext();
        var tag = Guid.NewGuid().ToString("N")[..8];
        var category = new Category { Name = tag };
        var brand = new Brand { Name = tag };
        var a = new Product { Title = "A", Description = "", StockQuantity = 5, Category = category, Brand = brand };
        var b = new Product { Title = "B", Description = "", StockQuantity = 5, Category = category, Brand = brand };
        db.AddRange(a, b);
        await db.SaveChangesAsync();

        var order = new OrderHeader
        {
            ApplicationUserId = Customer + tag, Email = $"{tag}@example.test", Name = tag,
            OrderDate = _clock.Now, ShippingDate = shipped ?? _clock.Now, DeliveredDate = status == OrderStatuses.Delivered ? _clock.Now : null,
            OrderSubtotal = 250, DiscountAmount = discount, OrderTotal = 250 - (discount ?? 0),
            PaymentMethod = PaymentMethods.Geidea, PaymentStatus = PaymentStatuses.Paid, OrderStatus = status, StockTaken = true,
            Details =
            {
                new OrderDetail { ProductId = a.Id, Count = 2, Price = 100, PromoCodeDiscountAmount = shares.Item1 },
                new OrderDetail { ProductId = b.Id, Count = 1, Price = 50, PromoCodeDiscountAmount = shares.Item2 }
            }
        };
        db.OrderHeaders.Add(order);
        await db.SaveChangesAsync();
        return new Seeded(
            order.Id, a.Id, order.Details.Single(d => d.ProductId == a.Id).Id, order.Details.Single(d => d.ProductId == b.Id).Id,
            order.ApplicationUserId);
    }

    private async Task<ReturnRequestDto> RequestAsync(Seeded order, params (int Line, int Quantity)[] items)
    {
        await using var db = _fixture.CreateContext();
        return await Returns(db).CreateReturnAsync(
            new CreateReturnRequest
            {
                OrderId = order.Id, Reason = "x",
                Items = items.Select(i => new CreateReturnItemRequest { OrderDetailId = i.Line, Quantity = i.Quantity }).ToList()
            },
            order.User);
    }

    /// <summary>A return whose goods have arrived.</summary>
    private async Task<int> ReceivedAsync(Seeded order, params (int Line, int Quantity)[] items)
    {
        var created = await RequestAsync(order, items);
        await using var db = _fixture.CreateContext();
        await Returns(db).ApproveReturnAsync(created.Id, new ApproveReturnRequest());
        await Returns(db).MarkReturnReceivedAsync(created.Id);
        return created.Id;
    }

    private async Task CompleteAsync(int returnId, IInventoryService? inventory = null)
    {
        await using var db = _fixture.CreateContext();
        await Returns(db, inventory).CompleteReturnAsync(returnId, new CompleteReturnRequest { SendRefund = true });
    }

    private async Task<string?> StatusAsync(Seeded order)
    {
        await using var db = _fixture.CreateContext();
        return await db.OrderHeaders.Where(o => o.Id == order.Id).Select(o => o.OrderStatus).SingleAsync();
    }

    private async Task<int> StockAsync(Seeded order)
    {
        await using var db = _fixture.CreateContext();
        return await db.Products.Where(p => p.Id == order.ProductId).Select(p => p.StockQuantity).SingleAsync();
    }

    private async Task<OrderDto> GetOrderAsync(Seeded order)
    {
        await using var db = _fixture.CreateContext();
        return (await new OrderService(
            db, null!, Tokens, NoOp<IOrderNotificationService>.Create(), null!, NullLogger<OrderService>.Instance, _clock)
            .GetOrderAsync(order.Id, order.User, null))!;
    }

    private static OrderAccessTokenService Tokens { get; } = new(new EphemeralDataProtectionProvider());

    private OrderAuditTrail Audit(AppDbContext db) => new(db, _clock, new HttpContextAccessor());

    private InventoryService Inventory(AppDbContext db) =>
        new(db, _clock, NoOp<IAdminNotificationService>.Create(), NoOp<IStockNotificationFulfillmentService>.Create(),
            null!, NullLogger<InventoryService>.Instance);

    private OrderReversal Reversal(AppDbContext db) =>
        new(Inventory(db), new PromoCodeService(db, _clock), Audit(db), NullLogger<OrderReversal>.Instance);

    private OrderRefundService Refunds(AppDbContext db) =>
        new(db, _clock, _gateway, Reversal(db), Audit(db), NullLogger<OrderRefundService>.Instance);

    private ReturnService Returns(AppDbContext db, IInventoryService? inventory = null) =>
        new(db, _clock, inventory ?? Inventory(db), NoOp<IEmailService>.Create(), NoOp<IAdminNotificationService>.Create(),
            Tokens, Refunds(db), Audit(db), _log);

    private AdminOrderActionService Actions(AppDbContext db) =>
        new(db, _clock, NoOp<IPaymentService>.Create(), NoOp<IOrderNotificationService>.Create(), Inventory(db),
            new PromoCodeService(db, _clock), _gateway, Refunds(db), Reversal(db), Audit(db), NullLogger<AdminOrderActionService>.Instance);

    private sealed class TestClock : IDateTimeProvider
    {
        public DateTime Now { get; set; } = new(2026, 12, 24, 12, 0, 0);
        public DateTime UtcNow => Now;
    }

    private sealed class SendingGateway : IOrderGateway
    {
        public List<decimal> Sent { get; } = [];
        public bool CanRefund(OrderHeader order) => true;

        public Task<string?> CaptureOnShippingAsync(OrderHeader order, string carrier, DateTime shippedAt, CancellationToken cancellationToken) =>
            Task.FromResult<string?>(null);

        public Task<(bool Ok, bool Blocking, string Message)> CancelAsync(OrderHeader order, CancellationToken cancellationToken) =>
            Task.FromResult((true, false, ""));

        public Task<GatewayRefund> RefundAsync(OrderHeader order, OrderRefund refund, bool wholeOrder)
        {
            Sent.Add(refund.Amount);
            return Task.FromResult(new GatewayRefund(GatewayRefundOutcome.Sent, "r-1"));
        }
    }

    private sealed class ErrorLog : ILogger<ReturnService>
    {
        public int Errors { get; private set; }
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Error)
                Errors++;
        }
    }
}

/// <summary>Stock that cannot be changed right now.</summary>
public class FailingInventory : NoOp<IInventoryService>
{
    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
        targetMethod!.Name == nameof(IInventoryService.RestoreStockForReturnAsync)
            ? Task.FromException(new TimeoutException("The database did not answer."))
            : base.Invoke(targetMethod, args);
}
