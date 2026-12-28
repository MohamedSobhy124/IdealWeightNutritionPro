using IdealWeightNutrition.Api;
using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Application.Tests.Payments;
using IdealWeightNutrition.Contracts.Orders;
using IdealWeightNutrition.Contracts.Returns;
using IdealWeightNutrition.Domain.Catalogue;
using IdealWeightNutrition.Domain.Checkout;
using IdealWeightNutrition.Domain.Constants;
using IdealWeightNutrition.Domain.Identity;
using IdealWeightNutrition.Domain.Promotions;
using IdealWeightNutrition.Domain.Returns;
using IdealWeightNutrition.Infrastructure.Persistence;
using IdealWeightNutrition.Infrastructure.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace IdealWeightNutrition.Application.Tests.Orders;

/// <summary>Refunds, cancellations and returns against a real database, with a stand-in for the gateway.</summary>
[Trait("Category", "Database")]
public sealed class RefundDatabaseTests : IClassFixture<LocalDbFixture>
{
    /// <summary>Two units at 50 were ordered and already taken out of a stock of 10.</summary>
    private const int StockAfterOrder = 8;

    private readonly LocalDbFixture _fixture;
    private readonly FakeGateway _gateway = new();
    private readonly TestClock _clock = new();

    public RefundDatabaseTests(LocalDbFixture fixture) => _fixture = fixture;

    // ---- PAY-02

    [Fact]
    public async Task Refunds_add_up_and_stop_at_the_order_total()
    {
        var order = await SeedAsync(status: OrderStatuses.Delivered);

        await RefundAsync(order, 60);
        Assert.Equal((OrderStatuses.Delivered, PaymentStatuses.PartiallyRefunded), await StateAsync(order));

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => RefundAsync(order, 60));
        Assert.Contains("40.00", error.Message);

        await RefundAsync(order, 40);
        Assert.Equal((OrderStatuses.Refunded, PaymentStatuses.Refunded), await StateAsync(order));
        Assert.Equal([60m, 40m], _gateway.Sent);
    }

    [Fact]
    public async Task Parallel_full_refunds_send_the_money_once()
    {
        var order = await SeedAsync();
        _gateway.Delay = TimeSpan.FromMilliseconds(200);

        var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(async _ =>
        {
            try { await RefundAsync(order, 100); return true; }
            catch (InvalidOperationException) { return false; }
        }));

        Assert.Single(results, ok => ok);
        Assert.Equal([100m], _gateway.Sent);
        Assert.Equal(10, await StockAsync(order));
    }

    [Fact]
    public async Task The_same_request_sent_twice_is_one_refund()
    {
        var order = await SeedAsync();
        var request = new RefundOrderRequest { RefundAmount = 30, RequestKey = "click-1" };

        await RefundAsync(order, request);
        await RefundAsync(order, request);

        Assert.Equal([30m], _gateway.Sent);
    }

    [Fact]
    public async Task A_refused_refund_changes_nothing_and_can_be_tried_again()
    {
        var order = await SeedAsync();
        _gateway.Outcome = GatewayRefundOutcome.Refused;
        await Assert.ThrowsAsync<InvalidOperationException>(() => RefundAsync(order, 100));
        Assert.Equal((OrderStatuses.Paid, PaymentStatuses.Paid), await StateAsync(order));

        _gateway.Outcome = GatewayRefundOutcome.Sent;
        await RefundAsync(order, 100);

        Assert.Equal((OrderStatuses.Refunded, PaymentStatuses.Refunded), await StateAsync(order));
    }

    [Theory]
    [InlineData(true, PaymentStatuses.Refunded)]
    [InlineData(false, PaymentStatuses.Paid)]
    public async Task An_unclear_refund_blocks_the_order_until_staff_check_it(bool wasSent, string paymentStatus)
    {
        var order = await SeedAsync();
        _gateway.Outcome = GatewayRefundOutcome.Unknown;
        await Assert.ThrowsAsync<InvalidOperationException>(() => RefundAsync(order, 100));

        _gateway.Outcome = GatewayRefundOutcome.Sent;
        await Assert.ThrowsAsync<InvalidOperationException>(() => RefundAsync(order, 100));
        await using var db = _fixture.CreateContext();
        await Assert.ThrowsAsync<InvalidOperationException>(() => Actions(db).StartProcessingAsync(order.Id));
        var detail = await Orders(db).GetOrderAsync(order.Id, isAdmin: true);
        Assert.Empty(detail!.AllowedActions);
        var refund = Assert.Single(detail.Refunds);
        Assert.Equal(OrderRefundStatuses.NeedsCheck, refund.Status);

        await Actions(db).ResolveRefundAsync(order.Id, refund.Id, new ResolveRefundRequest { WasSent = wasSent });

        Assert.Equal(paymentStatus, (await StateAsync(order)).Payment);
        Assert.Equal(wasSent ? 0 : 1, (await Orders(db).GetOrderAsync(order.Id, isAdmin: true))!.AllowedActions.Count(a => a == OrderActions.Refund));
        Assert.Single(_gateway.Sent);
    }

    [Fact]
    public async Task A_refund_cut_off_by_a_restart_can_be_checked_after_a_few_minutes()
    {
        var order = await SeedAsync();
        await using var db = _fixture.CreateContext();
        var refund = new OrderRefund { OrderHeaderId = order.Id, Amount = 100, CreatedAt = _clock.Now };
        db.OrderRefunds.Add(refund);
        await db.SaveChangesAsync();
        var answer = new ResolveRefundRequest { WasSent = false };

        await Assert.ThrowsAsync<InvalidOperationException>(() => Actions(db).ResolveRefundAsync(order.Id, refund.Id, answer));
        _clock.Now += OrderRefundService.StuckAfter + TimeSpan.FromSeconds(1);
        Assert.Equal(OrderRefundStatuses.NeedsCheck, Assert.Single((await Orders(db).GetOrderAsync(order.Id, isAdmin: true))!.Refunds).Status);
        await Actions(db).ResolveRefundAsync(order.Id, refund.Id, answer);

        await RefundAsync(order, 100);
    }

    [Fact]
    public async Task A_refund_made_elsewhere_is_recorded_without_sending_money()
    {
        var order = await SeedAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => RefundAsync(order, new RefundOrderRequest { RefundAmount = 100, RecordOnly = true }));

        await RefundAsync(order, new RefundOrderRequest { RefundAmount = 100, RecordOnly = true, Reference = "BANK-1" });

        Assert.Equal(PaymentStatuses.Refunded, (await StateAsync(order)).Payment);
        Assert.Empty(_gateway.Sent);
    }

    [Fact]
    public async Task An_old_partial_refund_without_an_amount_must_be_recorded_first()
    {
        var order = await SeedAsync(payment: PaymentStatuses.PartiallyRefunded);

        await Assert.ThrowsAsync<InvalidOperationException>(() => RefundAsync(order, 100));

        Assert.Empty(_gateway.Sent);
    }

    // ---- PAY-16

    [Theory]
    [InlineData(OrderStatuses.Processing, false, 10, 0)]
    [InlineData(OrderStatuses.Delivered, false, StockAfterOrder, 1)]
    [InlineData(OrderStatuses.Delivered, true, 10, 1)]
    public async Task A_full_refund_gives_back_stock_and_promo(string status, bool restock, int stock, int promoUses)
    {
        var order = await SeedAsync(status: status);

        await RefundAsync(order, new RefundOrderRequest { RefundAmount = 100, Restock = restock });

        Assert.Equal(stock, await StockAsync(order));
        await using var db = _fixture.CreateContext();
        Assert.Equal(promoUses, await db.PromoCodeUsages.CountAsync(u => u.OrderId == order.Id));
    }

    [Fact]
    public async Task A_partial_refund_leaves_stock_alone()
    {
        var order = await SeedAsync(status: OrderStatuses.Processing);
        await RefundAsync(order, 50);
        Assert.Equal(StockAfterOrder, await StockAsync(order));
    }

    // ---- PAY-03 and PAY-10

    [Fact]
    public async Task A_paid_order_cannot_be_force_cancelled()
    {
        var order = await SeedAsync();
        await using var db = _fixture.CreateContext();
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => Actions(db).ForceCancelAsync(order.Id, new ForceOrderActionRequest { Reason = "x" }));
        Assert.Equal((OrderStatuses.Paid, PaymentStatuses.Paid), await StateAsync(order));
    }

    [Fact]
    public async Task A_forced_cancel_needs_a_reason_and_closes_the_payment_page()
    {
        var order = await SeedAsync(OrderStatuses.Pending, PaymentStatuses.Pending);
        await using var db = _fixture.CreateContext();
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => Actions(db).ForceCancelAsync(order.Id, new ForceOrderActionRequest { Reason = " " }));

        await Actions(db).ForceCancelAsync(order.Id, new ForceOrderActionRequest { Reason = "duplicate" });

        Assert.Equal((OrderStatuses.Cancelled, PaymentStatuses.Cancelled), await StateAsync(order));
        Assert.Equal(1, _gateway.Cancels);
        Assert.Equal(StockAfterOrder, await StockAsync(order)); // an unpaid online order never took stock
    }

    [Fact]
    public async Task Forced_completion_of_an_unpaid_order_takes_its_stock_once()
    {
        var order = await SeedAsync(OrderStatuses.Pending, PaymentStatuses.Pending);
        await using var db = _fixture.CreateContext();

        await Actions(db).ForceCompleteAsync(order.Id, new ForceOrderActionRequest());

        Assert.Equal((OrderStatuses.Delivered, PaymentStatuses.Paid), await StateAsync(order));
        Assert.Equal(StockAfterOrder - 2, await StockAsync(order));
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => Actions(db).ForceCompleteAsync(order.Id, new ForceOrderActionRequest()));
    }

    /// <summary>The gateway has done its part by then, so the order must not stay behind.</summary>
    [Theory]
    [InlineData("cancel", OrderStatuses.Cancelled, PaymentStatuses.Cancelled, 10)]
    [InlineData("force cancel", OrderStatuses.Cancelled, PaymentStatuses.Cancelled, StockAfterOrder)]
    [InlineData("ship", OrderStatuses.Shipped, PaymentStatuses.Paid, StockAfterOrder)]
    public async Task A_step_is_finished_when_staff_close_the_page_after_the_gateway_answered(
        string step, string orderStatus, string paymentStatus, int stock)
    {
        var order = step == "force cancel" ? await SeedAsync(OrderStatuses.Pending, PaymentStatuses.Pending) : await SeedAsync();
        using var page = new CancellationTokenSource();
        _gateway.Answered = page.Cancel;

        await using (var db = _fixture.CreateContext())
        {
            await (step switch
            {
                "cancel" => Actions(db).CancelOrderAsync(order.Id, page.Token),
                "ship" => Actions(db).ShipOrderAsync(order.Id, new ShipOrderRequest { Carrier = "Aramex", TrackingNumber = "1" }, page.Token),
                _ => Actions(db).ForceCancelAsync(order.Id, new ForceOrderActionRequest { Reason = "x" }, page.Token)
            });
        }

        Assert.True(page.IsCancellationRequested);
        Assert.Equal((orderStatus, paymentStatus), await StateAsync(order));
        Assert.Equal(stock, await StockAsync(order));
    }

    [Fact]
    public async Task Parallel_cancels_return_stock_once()
    {
        var order = await SeedAsync(OrderStatuses.Pending, PaymentStatuses.Pending, PaymentMethods.Cod);

        var results = await Task.WhenAll(Enumerable.Range(0, 5).Select(async _ =>
        {
            await using var db = _fixture.CreateContext();
            try { await Actions(db).CancelOrderAsync(order.Id); return true; }
            catch (InvalidOperationException) { return false; }
        }));

        Assert.Single(results, ok => ok);
        Assert.Equal(10, await StockAsync(order));
    }

    // ---- PAY-18

    [Fact]
    public async Task Editing_a_cash_order_moves_the_stock_difference()
    {
        var order = await SeedAsync(OrderStatuses.Pending, PaymentStatuses.Pending, PaymentMethods.Cod);

        await EditAsync(order, quantity: 5);
        Assert.Equal(5, await StockAsync(order));
        await EditAsync(order, quantity: 1);
        Assert.Equal(9, await StockAsync(order));

        await Assert.ThrowsAsync<InvalidOperationException>(() => EditAsync(order, quantity: 50));
        await using var db = _fixture.CreateContext();
        Assert.Equal(1, await db.OrderDetails.Where(d => d.OrderHeaderId == order.Id).Select(d => d.Count).SingleAsync());
        Assert.Equal(9, await StockAsync(order));
    }

    [Fact]
    public async Task Items_of_a_paid_order_cannot_be_changed()
    {
        var order = await SeedAsync();
        await Assert.ThrowsAsync<InvalidOperationException>(() => EditAsync(order, quantity: 1));
        Assert.Equal(StockAfterOrder, await StockAsync(order));
    }

    // ---- PAY-04

    [Fact]
    public async Task Completing_a_return_sends_only_its_own_amount()
    {
        var order = await SeedAsync(OrderStatuses.ReturnApproved);
        var returnId = await SeedReturnAsync(order, quantity: 1, amount: 50);

        await CompleteAsync(returnId, new CompleteReturnRequest { SendRefund = true });

        Assert.Equal([50m], _gateway.Sent);
        Assert.Equal((OrderStatuses.Returned, PaymentStatuses.PartiallyRefunded), await StateAsync(order));
        Assert.Equal(StockAfterOrder + 1, await StockAsync(order));

        // The rest can still be refunded, and the returned unit is not put back a second time.
        await RefundAsync(order, new RefundOrderRequest { RefundAmount = 50, Restock = true });
        Assert.Equal(PaymentStatuses.Refunded, (await StateAsync(order)).Payment);
        Assert.Equal(10, await StockAsync(order));
    }

    [Fact]
    public async Task A_return_stays_open_when_the_refund_fails()
    {
        var order = await SeedAsync(OrderStatuses.ReturnApproved);
        var returnId = await SeedReturnAsync(order, 1, 50);
        _gateway.Outcome = GatewayRefundOutcome.Refused;

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => CompleteAsync(returnId, new CompleteReturnRequest { SendRefund = true }));

        await using var db = _fixture.CreateContext();
        Assert.Equal(ReturnStatuses.Processing, (await db.ReturnRequests.SingleAsync(r => r.Id == returnId)).Status);
        Assert.Equal(StockAfterOrder, await StockAsync(order));
        _gateway.Outcome = GatewayRefundOutcome.Sent;
        await CompleteAsync(returnId, new CompleteReturnRequest { SendRefund = true });
    }

    [Fact]
    public async Task Parallel_completions_refund_and_restock_once()
    {
        var order = await SeedAsync(OrderStatuses.ReturnApproved);
        var returnId = await SeedReturnAsync(order, 1, 50);
        _gateway.Delay = TimeSpan.FromMilliseconds(200);

        var results = await Task.WhenAll(Enumerable.Range(0, 5).Select(async _ =>
        {
            try { await CompleteAsync(returnId, new CompleteReturnRequest { SendRefund = true }); return true; }
            catch (InvalidOperationException) { return false; }
        }));

        Assert.Single(results, ok => ok);
        Assert.Equal([50m], _gateway.Sent);
        Assert.Equal(StockAfterOrder + 1, await StockAsync(order));
    }

    [Theory]
    [InlineData(PaymentMethods.Geidea, PaymentStatuses.Paid, null, false, null)]
    [InlineData(PaymentMethods.Geidea, PaymentStatuses.Paid, "BANK-1", true, PaymentStatuses.PartiallyRefunded)]
    [InlineData(PaymentMethods.Cod, PaymentStatuses.Pending, null, true, PaymentStatuses.PartiallyRefunded)]
    [InlineData(PaymentMethods.Cod, PaymentStatuses.DelayedPayment, null, true, PaymentStatuses.DelayedPayment)]
    public async Task Recording_a_return_refund_sends_nothing(
        string method, string payment, string? reference, bool completes, string? paymentAfter)
    {
        var order = await SeedAsync(OrderStatuses.ReturnApproved, payment, method);
        var returnId = await SeedReturnAsync(order, 1, 50);
        var request = new CompleteReturnRequest { RefundTransactionId = reference };

        if (completes)
        {
            await CompleteAsync(returnId, request);
            Assert.Equal(paymentAfter, (await StateAsync(order)).Payment);
        }
        else
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => CompleteAsync(returnId, request));
        }

        Assert.Empty(_gateway.Sent);
    }

    // ---- 2026-12-order-refunds.sql

    [Fact]
    public async Task The_database_script_creates_the_table_and_imports_old_refunds()
    {
        // Its own database: the script only acts when the table does not exist yet.
        var fixture = new LocalDbFixture();
        await fixture.InitializeAsync();
        try
        {
            await using var db = fixture.CreateContext();
            var partial = await SeedAsync(payment: PaymentStatuses.PartiallyRefunded, db: db);
            var reopened = await SeedAsync(db: db);
            void Log(int orderId, string action, string details) => db.OrderAuditLogs.Add(
                new OrderAuditLog { OrderHeaderId = orderId, Action = action, ActionDetails = details, ActionDate = DateTime.UtcNow });
            Log(partial.Id, "Refund Order", "Amount: AED 20.50, Reason: 2 items");
            Log(partial.Id, "OrderRefunded", "Order refunded. Amount: $1,010.00, Full: False, Gateway: Geidea, Reason: ");
            Log(partial.Id, "Refund Order", "no amount here");
            Log(reopened.Id, "Refund Order", "Amount: AED 5.00");
            await db.SaveChangesAsync();
            await db.Database.ExecuteSqlRawAsync("DROP TABLE OrderRefunds");

            await DatabaseInitializer.EnsureOrderRefundsTableAsync(db, NullLogger.Instance);
            await DatabaseInitializer.EnsureOrderRefundsTableAsync(db, NullLogger.Instance);

            var imported = await db.OrderRefunds.AsNoTracking().OrderBy(r => r.Amount).ToListAsync();
            Assert.Equal([20.50m, 1010m], imported.Select(r => r.Amount));
            Assert.All(imported, r => Assert.Equal((partial.Id, OrderRefundStatuses.Succeeded), (r.OrderHeaderId, r.Status)));

            // The index the script creates lets only one refund be open.
            db.OrderRefunds.AddRange(
                new OrderRefund { OrderHeaderId = partial.Id, Amount = 1, CreatedAt = DateTime.UtcNow },
                new OrderRefund { OrderHeaderId = partial.Id, Amount = 1, CreatedAt = DateTime.UtcNow });
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }
        finally
        {
            await fixture.DisposeAsync();
        }
    }

    [Fact]
    public async Task Delivered_cash_orders_become_paid_and_can_be_refunded()
    {
        var order = await SeedAsync(OrderStatuses.Shipped, PaymentStatuses.Pending, PaymentMethods.Cod);
        await using (var db = _fixture.CreateContext())
            await Actions(db).MarkDeliveredAsync(order.Id, new DeliverOrderRequest());
        Assert.Equal((OrderStatuses.Delivered, PaymentStatuses.Paid), await StateAsync(order));

        await RefundAsync(order, 40);
        Assert.Equal((OrderStatuses.Delivered, PaymentStatuses.PartiallyRefunded), await StateAsync(order));
        Assert.Empty(_gateway.Sent);
    }

    [Fact]
    public async Task Cash_that_was_not_collected_is_recorded_later_and_only_once()
    {
        var order = await SeedAsync(OrderStatuses.Shipped, PaymentStatuses.Pending, PaymentMethods.Cod);
        await using (var db = _fixture.CreateContext())
            await Actions(db).MarkDeliveredAsync(order.Id, new DeliverOrderRequest { CashCollected = false });
        Assert.Equal((OrderStatuses.Delivered, PaymentStatuses.Pending), await StateAsync(order));

        var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(async _ =>
        {
            await using var db = _fixture.CreateContext();
            try { await Actions(db).CollectCashAsync(order.Id); return 1; }
            catch (InvalidOperationException) { return 0; }
        }));

        Assert.Equal(1, results.Sum());
        Assert.Equal((OrderStatuses.Delivered, PaymentStatuses.Paid), await StateAsync(order));
    }

    [Theory]
    [InlineData(PaymentMethods.Cod, PaymentStatuses.DelayedPayment)] // a company order on account
    [InlineData(PaymentMethods.Geidea, PaymentStatuses.Paid)]
    public async Task Delivering_leaves_other_payments_alone(string method, string payment)
    {
        var order = await SeedAsync(OrderStatuses.Shipped, payment, method);
        await using (var db = _fixture.CreateContext())
            await Actions(db).MarkDeliveredAsync(order.Id, new DeliverOrderRequest());
        Assert.Equal((OrderStatuses.Delivered, payment), await StateAsync(order));
    }

    // ---- helpers

    private sealed record Seeded(int Id, int ProductId, int LineId);

    private async Task<Seeded> SeedAsync(
        string status = OrderStatuses.Paid,
        string payment = PaymentStatuses.Paid,
        string method = PaymentMethods.Geidea,
        AppDbContext? db = null)
    {
        await using var own = db is null ? _fixture.CreateContext() : null;
        db ??= own!;
        var tag = Guid.NewGuid().ToString("N")[..8];
        var user = new ApplicationUser { Id = tag, UserName = tag, Email = $"{tag}@example.test" };
        db.Users.Add(user);
        var product = new Product
        {
            Title = tag, Description = "", StockQuantity = StockAfterOrder,
            Category = new Category { Name = tag }, Brand = new Brand { Name = tag }
        };
        var promo = new PromoCode
        {
            Code = tag, Description = "", DiscountType = DiscountType.FixedAmount, DiscountValue = 5, TimesUsed = 1,
            StartDate = DateTime.UtcNow, EndDate = DateTime.UtcNow.AddDays(1), CreatedDate = DateTime.UtcNow
        };
        db.AddRange(product, promo);
        await db.SaveChangesAsync();

        var order = new OrderHeader
        {
            ApplicationUserId = user.Id, Email = user.Email, Name = tag, PhoneNumber = "0", StreetAddress = "", City = "Dubai",
            OrderDate = DateTime.UtcNow, OrderTotal = 100, OrderSubtotal = 100, SessionId = "s", PaymentIntentId = "p",
            PaymentMethod = method, PaymentStatus = payment, OrderStatus = status, PromoCodeId = promo.Id,
            Details = { new OrderDetail { ProductId = product.Id, Count = 2, Price = 50 } }
        };
        db.OrderHeaders.Add(order);
        await db.SaveChangesAsync();
        db.PromoCodeUsages.Add(new PromoCodeUsage { PromoCodeId = promo.Id, UserId = user.Id, OrderId = order.Id, UsedDate = DateTime.UtcNow });
        await db.SaveChangesAsync();
        return new Seeded(order.Id, product.Id, order.Details.Single().Id);
    }

    private async Task<int> SeedReturnAsync(Seeded order, int quantity, decimal amount)
    {
        await using var db = _fixture.CreateContext();
        var request = new ReturnRequest
        {
            OrderHeaderId = order.Id, Reason = "x", Status = ReturnStatuses.Processing, RequestDate = DateTime.UtcNow, RefundAmount = amount,
            Items = { new ReturnRequestItem { OrderDetailId = order.LineId, Quantity = quantity, ReturnPrice = amount } }
        };
        db.ReturnRequests.Add(request);
        await db.SaveChangesAsync();
        return request.Id;
    }

    [Fact]
    public async Task Employees_change_quantities_but_not_prices()
    {
        var order = await SeedAsync(OrderStatuses.Pending, PaymentStatuses.Pending, PaymentMethods.Cod);
        await EditAsync(order, quantity: 3, isAdmin: false);
        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => EditAsync(order, quantity: 3, price: 1, isAdmin: false));
        Assert.Equal("Only an administrator can change a price.", refused.Message);
        await EditAsync(order, quantity: 3, price: 40);
    }

    private Task RefundAsync(Seeded order, decimal amount) => RefundAsync(order, new RefundOrderRequest { RefundAmount = amount });

    private async Task RefundAsync(Seeded order, RefundOrderRequest request)
    {
        await using var db = _fixture.CreateContext();
        await Actions(db).RefundOrderAsync(order.Id, request);
    }

    private async Task EditAsync(Seeded order, int quantity, decimal price = 50, bool isAdmin = true)
    {
        await using var db = _fixture.CreateContext();
        await Actions(db).UpdateOrderLineAsync(
            order.Id, new UpdateOrderLineRequest { OrderDetailId = order.LineId, Quantity = quantity, UnitPrice = price }, isAdmin);
    }

    private async Task CompleteAsync(int returnId, CompleteReturnRequest request)
    {
        await using var db = _fixture.CreateContext();
        await new ReturnService(
            db, _clock, Inventory(db), NoOp<IEmailService>.Create(), NoOp<IAdminNotificationService>.Create(),
            NoOp<IOrderAccessTokenService>.Create(), Refunds(db), Audit(db), NullLogger<ReturnService>.Instance).CompleteReturnAsync(returnId, request);
    }

    private async Task<(string Order, string Payment)> StateAsync(Seeded order)
    {
        await using var db = _fixture.CreateContext();
        var row = await db.OrderHeaders.AsNoTracking().SingleAsync(o => o.Id == order.Id);
        return (row.OrderStatus!, row.PaymentStatus!);
    }

    private async Task<int> StockAsync(Seeded order)
    {
        await using var db = _fixture.CreateContext();
        return await db.Products.Where(p => p.Id == order.ProductId).Select(p => p.StockQuantity).SingleAsync();
    }

    private InventoryService Inventory(AppDbContext db) =>
        new(db, _clock, NoOp<IAdminNotificationService>.Create(), NoOp<IStockNotificationFulfillmentService>.Create(),
            null!, NullLogger<InventoryService>.Instance);

    private OrderReversal Reversal(AppDbContext db) =>
        new(Inventory(db), new PromoCodeService(db, _clock), Audit(db), NullLogger<OrderReversal>.Instance);

    private OrderAuditTrail Audit(AppDbContext db) => new(db, _clock, new HttpContextAccessor());

    private OrderRefundService Refunds(AppDbContext db) =>
        new(db, _clock, _gateway, Reversal(db), Audit(db), NullLogger<OrderRefundService>.Instance);

    private AdminOrderService Orders(AppDbContext db) => new(db, _gateway, Refunds(db));

    private AdminOrderActionService Actions(AppDbContext db) =>
        new(db, _clock, NoOp<IPaymentService>.Create(), NoOp<IOrderNotificationService>.Create(), Inventory(db),
            new PromoCodeService(db, _clock), _gateway, Refunds(db), Reversal(db), Audit(db), NullLogger<AdminOrderActionService>.Instance);

    private sealed class TestClock : IDateTimeProvider
    {
        public DateTime Now { get; set; } = DateTime.UtcNow;
        public DateTime UtcNow => Now;
    }

    private sealed class FakeGateway : IOrderGateway
    {
        private readonly List<decimal> _sent = [];
        private int _cancels;

        public GatewayRefundOutcome Outcome { get; set; } = GatewayRefundOutcome.Sent;
        public TimeSpan Delay { get; set; }
        public Action? Answered { get; set; }
        public int Cancels => _cancels;
        /// <summary>Every amount that left, or may have left, for the customer.</summary>
        public IReadOnlyList<decimal> Sent { get { lock (_sent) return _sent.ToList(); } }

        public Task<string?> CaptureOnShippingAsync(OrderHeader order, string carrier, DateTime shippedAt, CancellationToken cancellationToken)
        {
            Answered?.Invoke();
            return Task.FromResult<string?>(null);
        }

        public Task<(bool Ok, bool Blocking, string Message)> CancelAsync(OrderHeader order, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _cancels);
            Answered?.Invoke();
            return Task.FromResult((true, false, "Cancelled."));
        }

        public bool CanRefund(OrderHeader order) => OrderRules.IsOnlineMethod(order.PaymentMethod);

        public async Task<GatewayRefund> RefundAsync(OrderHeader order, OrderRefund refund, bool wholeOrder)
        {
            await Task.Delay(Delay);
            if (Outcome != GatewayRefundOutcome.Refused)
                lock (_sent) _sent.Add(refund.Amount);
            return new GatewayRefund(Outcome, "r1", "message");
        }
    }
}
