using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Application.Errors;
using IdealWeightNutrition.Contracts.Cart;
using IdealWeightNutrition.Contracts.Checkout;
using IdealWeightNutrition.Contracts.Services;
using IdealWeightNutrition.Domain.Catalogue;
using IdealWeightNutrition.Domain.Checkout;
using IdealWeightNutrition.Domain.Constants;
using IdealWeightNutrition.Domain.Promotions;
using IdealWeightNutrition.Domain.Services;
using IdealWeightNutrition.Infrastructure.Options;
using IdealWeightNutrition.Infrastructure.Persistence;
using IdealWeightNutrition.Infrastructure.Services;
using IdealWeightNutrition.Utility;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using MsOptions = Microsoft.Extensions.Options.Options;

namespace IdealWeightNutrition.Application.Tests.Payments;

/// <summary>
/// What Geidea, Tabby and Tamara are sent, and what their answers do to an order or a service purchase.
/// The expected requests are in the folder GatewayRequests: a difference there means that a payment is
/// started with other amounts, references or addresses than before.
/// </summary>
[Trait("Category", "Database")]
public sealed class GatewayCallDatabaseTests : IClassFixture<LocalDbFixture>, IDisposable
{
    private const string Geidea = PaymentMethods.Geidea;
    private const string Tabby = PaymentMethods.Tabby;
    private const string Tamara = PaymentMethods.Tamara;
    private const string TamaraToken = "tamara-notification-token";

    private readonly LocalDbFixture _fixture;
    private readonly GatewayStandIn _gateways = new();

    public GatewayCallDatabaseTests(LocalDbFixture fixture) => _fixture = fixture;

    public void Dispose() => _gateways.Dispose();

    [Theory]
    [InlineData(Geidea, GatewayStandIn.GeideaSession, GatewayStandIn.GeideaSession, "https://www.merchant.geidea.net/hpp/checkout/?sessionId=geidea-session")]
    [InlineData(Tamara, "tamara-checkout", GatewayStandIn.TamaraOrder, "https://checkout.tamara.test/1")]
    [InlineData(Tabby, GatewayStandIn.TabbyPayment, null, "https://checkout.tabby.test/1")]
    public async Task An_order_payment_is_started_like_this(string gateway, string session, string? intent, string page)
    {
        await using var db = _fixture.CreateContext();
        var (order, items, request) = await OrderAsync(db, gateway);

        var started = await Payments(db).InitiateAsync(order, items, request);

        Assert.Equal(page, started.RedirectUrl);
        AssertSent($"{gateway}-order", (order.Id, "ORDER"), (items[0].ProductId, "PRODUCT1"), (items[1].ProductId, "PRODUCT2"));
        var stored = await StoredOrderAsync(order.Id);
        Assert.Equal((session, intent), (stored.SessionId, stored.PaymentIntentId));
    }

    [Theory]
    [InlineData(Tamara)]
    [InlineData(Tabby)]
    public async Task The_payment_page_names_the_chosen_option(string gateway)
    {
        await using var db = _fixture.CreateContext();
        var (order, items, request) = await OrderAsync(db, gateway);
        var chosen = new CartItemDto
        {
            LineId = "1", ProductId = items[0].ProductId, Title = "Whey", VariantName = "Flavour: Chocolate", Slug = "whey", ImageUrl = "",
            Quantity = 1, UnitPrice = order.OrderTotal, LineTotal = order.OrderTotal, InStock = true
        };

        await Payments(db).InitiateAsync(order, [chosen], request);

        Assert.Contains(_gateways.Calls, c => c.Body.ValueKind == JsonValueKind.Object && c.Body.GetRawText().Contains("Whey (Flavour: Chocolate)"));
    }

    [Theory]
    [InlineData(Geidea, GatewayStandIn.GeideaSession, "https://www.merchant.geidea.net/hpp/checkout/?sessionId=geidea-session")]
    [InlineData(Tamara, GatewayStandIn.TamaraOrder, "https://checkout.tamara.test/1")]
    [InlineData(Tabby, GatewayStandIn.TabbyPayment, "https://checkout.tabby.test/1")]
    public async Task A_service_payment_is_started_like_this(string gateway, string session, string page)
    {
        await using var db = _fixture.CreateContext();
        var purchase = await PurchaseAsync(db, gateway);

        var started = await StartAsync(db, purchase);

        Assert.Equal(page, started.RedirectUrl);
        AssertSent($"{gateway}-service", (purchase.Id, "PURCHASE"), (purchase.ServiceSubscriptionId, "SERVICE"));
        var stored = await StoredPurchaseAsync(purchase.Id);
        Assert.Equal((session, gateway), (stored.SessionId, stored.PaymentIntentId));
    }

    [Theory]
    [InlineData("not_available", "Tabby cannot approve this payment. Please choose another payment method.")]
    [InlineData("order_amount_too_high", "This amount is above your limit with Tabby. Please choose another payment method.")]
    [InlineData("order_amount_too_low", "This amount is below the minimum for Tabby. Please choose another payment method.")]
    public async Task A_customer_tabby_turns_down_reads_a_sentence_and_not_a_code(string reason, string expected)
    {
        await using var db = _fixture.CreateContext();
        var (order, items, request) = await OrderAsync(db, Tabby);
        var purchase = await PurchaseAsync(db, Tabby);
        _gateways.Refuse("/checkout", 200, new
        {
            status = "rejected", configuration = new { products = new { installments = new { rejection_reason = reason } } }
        });

        foreach (var start in new Func<Task>[] { () => Payments(db).InitiateAsync(order, items, request), () => StartAsync(db, purchase) })
        {
            var refused = await Assert.ThrowsAsync<InvalidOperationException>(start);
            Assert.Equal((expected, true), (refused.Message, refused.IsForCaller()));
        }
    }

    [Theory]
    [InlineData(Geidea, "InProgress", "Success", 0)]
    [InlineData(Tamara, "new", "approved", 2)] // tries to authorise at every check, and once it is approved
    [InlineData(Tamara, "new", "authorised", 1)]
    [InlineData(Tamara, "new", "fully_captured", 1)]
    [InlineData(Tabby, "CREATED", "AUTHORIZED", 0)]
    [InlineData(Tabby, "CREATED", "CLOSED", 0)]
    public async Task A_payment_counts_once_the_gateway_confirms_it(string gateway, string open, string paid, int authorised)
    {
        await using var db = _fixture.CreateContext();
        var (order, items, request) = await OrderAsync(db, gateway);
        await Payments(db).InitiateAsync(order, items, request);

        Answers(gateway, order.Id.ToString(), open, order.OrderTotal);
        Assert.False((await Payments(db).CompleteAsync(order.Id, null, "guest")).IsPaid);
        Answers(gateway, order.Id.ToString(), paid, order.OrderTotal - 5);
        Assert.False((await Payments(db).CompleteAsync(order.Id, null, "guest")).IsPaid);
        Assert.Equal((OrderStatuses.Pending, PaymentStatuses.Pending), await StateAsync(order.Id));

        Answers(gateway, order.Id.ToString(), paid, order.OrderTotal);
        Assert.True((await Payments(db).CompleteAsync(order.Id, null, "guest")).IsPaid);

        Assert.Equal((OrderStatuses.Paid, PaymentStatuses.Paid), await StateAsync(order.Id));
        Assert.Equal(authorised, _gateways.Paths.Count(p => p.EndsWith("/authorise")));
        Assert.Equal(gateway == Geidea ? "geidea-order" : null, (await StoredOrderAsync(order.Id)).GatewayOrderId);
        await ForgetGeideaPaymentAsync(order.Id);
    }

    [Theory]
    [InlineData(Geidea, "InProgress", "Success")]
    [InlineData(Tamara, "new", "approved")]
    [InlineData(Tabby, "CREATED", "CLOSED")]
    public async Task A_service_payment_counts_once_the_gateway_confirms_it(string gateway, string open, string paid)
    {
        await using var db = _fixture.CreateContext();
        var purchase = await PurchaseAsync(db, gateway);
        await StartAsync(db, purchase);
        var reference = purchase.GatewayReference!;

        Answers(gateway, reference, open, purchase.AmountPaid);
        Assert.False((await Payments(db).CompleteServicePurchaseAsync(purchase.Id)).IsPaid);
        Answers(gateway, reference, paid, purchase.AmountPaid + 1);
        Assert.False((await Payments(db).CompleteServicePurchaseAsync(purchase.Id)).IsPaid);

        Answers(gateway, reference, paid, purchase.AmountPaid);
        Assert.True((await Payments(db).CompleteServicePurchaseAsync(purchase.Id)).IsPaid);

        Assert.Equal(ServicePayments.Approved, (await StoredPurchaseAsync(purchase.Id)).PaymentStatus);
        await ForgetGeideaPaymentAsync(purchase.Id);
    }

    /// <summary>Everything in the address the customer comes back with can be edited.</summary>
    [Theory]
    [InlineData(Tabby, true)]
    [InlineData(Tabby, false)]
    [InlineData(Tamara, true)]
    [InlineData(Tamara, false)]
    public async Task A_payment_named_in_the_return_address_must_be_for_this_order(string gateway, bool isOurs)
    {
        await using var db = _fixture.CreateContext();
        var (order, _, _) = await OrderAsync(db, gateway);
        var purchase = await PurchaseAsync(db, gateway);
        purchase.GatewayReference = Infrastructure.Payments.GatewayReference.ForService(purchase.Id);
        await db.SaveChangesAsync();
        Answers(gateway, isOurs ? order.Id.ToString() : "1", gateway == Tabby ? "CLOSED" : "approved", order.OrderTotal, "other-1");
        Answers(gateway, isOurs ? purchase.GatewayReference : "1", gateway == Tabby ? "CLOSED" : "approved", purchase.AmountPaid, "other-2");

        var payments = Payments(db);
        var ofOrder = gateway == Tabby
            ? await payments.HandleTabbyReturnAsync(order.Id, "success", "other-1", null, "guest")
            : await payments.HandleTamaraReturnAsync(order.Id, "success", "other-1", null, "guest");
        var ofPurchase = await payments.HandleServiceReturnAsync(purchase.Id, "success", "other-2", "other-2");

        Assert.Equal((isOurs, isOurs), (ofOrder.IsPaid, ofPurchase.IsPaid));
        var stored = await StoredOrderAsync(order.Id);
        Assert.Equal(isOurs ? "other-1" : null, stored.PaymentIntentId);
        Assert.Equal(isOurs ? "other-2" : null, (await StoredPurchaseAsync(purchase.Id)).SessionId);
        Assert.Equal(isOurs ? PaymentStatuses.Paid : PaymentStatuses.Pending, stored.PaymentStatus);
    }

    [Theory]
    [InlineData(Geidea, "InProgress", "Failed")]
    [InlineData(Tamara, "new", "declined")]
    [InlineData(Tabby, "CREATED", "REJECTED")]
    public async Task An_order_is_only_cancelled_when_the_gateway_itself_says_it_failed(string gateway, string open, string failed)
    {
        await using var db = _fixture.CreateContext();
        var (order, items, request) = await OrderAsync(db, gateway);
        await Payments(db).InitiateAsync(order, items, request);

        Answers(gateway, order.Id.ToString(), open, order.OrderTotal);
        await ComeBackAsync();
        Assert.Equal((OrderStatuses.Pending, PaymentStatuses.Pending), await StateAsync(order.Id));

        Answers(gateway, order.Id.ToString(), failed, order.OrderTotal);
        await ComeBackAsync();
        Assert.Equal((OrderStatuses.Cancelled, PaymentStatuses.Rejected), await StateAsync(order.Id));

        Task ComeBackAsync() => gateway switch
        {
            Geidea => Payments(db).HandleGeideaCallbackAsync(order.Id),
            Tamara => Payments(db).HandleTamaraReturnAsync(order.Id, "failure", GatewayStandIn.TamaraOrder, null, "guest"),
            _ => Payments(db).HandleTabbyReturnAsync(order.Id, "failure", GatewayStandIn.TabbyPayment, null, "guest")
        };
    }

    [Theory]
    [InlineData("approved", "approved", true, PaymentStatuses.Paid)]
    [InlineData("new", "approved", true, PaymentStatuses.Paid)]         // what the message says does not matter
    [InlineData("approved", "new", false, PaymentStatuses.Pending)]
    [InlineData("new", "expired", true, PaymentStatuses.Rejected)]
    [InlineData("expired", "new", true, PaymentStatuses.Pending)]
    public async Task Tamaras_message_is_checked_with_tamara(string inMessage, string atTamara, bool ok, string expected)
    {
        await using var db = _fixture.CreateContext();
        var (order, items, request) = await OrderAsync(db, Tamara);
        await Payments(db).InitiateAsync(order, items, request);
        order.PaymentIntentId = order.SessionId = $"tm-{order.Id}";
        var purchase = await PurchaseAsync(db, Tamara);
        await StartAsync(db, purchase);
        purchase.SessionId = $"tm-{purchase.Id}";
        await db.SaveChangesAsync();
        Answers(Tamara, order.Id.ToString(), atTamara, order.OrderTotal, order.SessionId);
        Answers(Tamara, purchase.GatewayReference!, atTamara, purchase.AmountPaid, purchase.SessionId);

        Assert.False((await SendAsync(order.SessionId, "wrong")).Success);
        Assert.Equal(PaymentStatuses.Pending, (await StoredOrderAsync(order.Id)).PaymentStatus);
        Assert.Equal(ok, (await SendAsync(order.SessionId, TamaraToken)).Success);
        Assert.Equal(ok, (await SendAsync(purchase.SessionId, TamaraToken)).Success);

        Assert.Equal(expected, (await StoredOrderAsync(order.Id)).PaymentStatus);
        Assert.Equal(
            expected == PaymentStatuses.Paid ? ServicePayments.Approved : expected,
            (await StoredPurchaseAsync(purchase.Id)).PaymentStatus);

        Task<TamaraWebhookAckResponse> SendAsync(string tamaraOrder, string token) => Payments(db).HandleTamaraWebhookAsync(
            new() { OrderId = tamaraOrder, OrderStatus = inMessage }, $"Bearer {token}");
    }

    [Theory]
    [InlineData(Geidea, "Success")]
    [InlineData(Tamara, "approved")]
    [InlineData(Tabby, "CLOSED")]
    public async Task The_job_settles_what_nobody_came_back_for(string gateway, string paid)
    {
        await using var db = _fixture.CreateContext();
        var (paidOrder, _, _) = await OrderAsync(db, gateway, minutesOld: 30);
        var (lostOrder, _, _) = await OrderAsync(db, gateway, minutesOld: 30);
        var paidPurchase = await PurchaseAsync(db, gateway, minutesOld: 30);
        var lostPurchase = await PurchaseAsync(db, gateway, minutesOld: 30);
        paidOrder.SessionId = paidOrder.PaymentIntentId = "p1";
        lostOrder.SessionId = lostOrder.PaymentIntentId = "p2";
        paidPurchase.SessionId = "p3";
        lostPurchase.SessionId = "p4";
        await db.SaveChangesAsync();
        Answers(gateway, paidOrder.Id.ToString(), paid, paidOrder.OrderTotal, "p1");
        Answers(gateway, paidPurchase.Id.ToString(), paid, paidPurchase.AmountPaid, "p3");

        await using (var own = _fixture.CreateContext())
            await Payments(own).VerifyPendingPaymentsAsync();

        Assert.Equal((OrderStatuses.Paid, PaymentStatuses.Paid), await StateAsync(paidOrder.Id));
        Assert.Equal((OrderStatuses.Cancelled, PaymentStatuses.Rejected), await StateAsync(lostOrder.Id));
        Assert.Equal(ServicePayments.Approved, (await StoredPurchaseAsync(paidPurchase.Id)).PaymentStatus);
        var lost = await StoredPurchaseAsync(lostPurchase.Id);
        Assert.Equal(("Cancelled", PaymentStatuses.Rejected), (lost.Status, lost.PaymentStatus));
    }

    // ---- PAY-31: the customer finished at Tamara, and Tamara does not confirm

    [Theory]
    [InlineData(500, true)]
    [InlineData(409, true)]
    [InlineData(500, false)]
    [InlineData(409, false)]
    public async Task An_unconfirmed_tamara_payment_waits_until_tamara_confirms_or_ends_it(int refusal, bool confirmedLater)
    {
        await using var db = _fixture.CreateContext();
        var (order, _, _) = await OrderAsync(db, Tamara, minutesOld: 30);
        var purchase = await PurchaseAsync(db, Tamara, minutesOld: 30);
        order.SessionId = order.PaymentIntentId = $"tm-{order.Id}";
        purchase.SessionId = $"tm-{purchase.Id}";
        await db.SaveChangesAsync();
        AtTamara("approved");
        _gateways.Refuse("/authorise", refusal, new { message = "Not now" });

        Assert.False((await Payments(db).HandleTamaraReturnAsync(order.Id, "success", null, null, "guest")).IsPaid);
        Assert.False((await Payments(db).CompleteServicePurchaseAsync(purchase.Id)).IsPaid);
        Assert.False((await Payments(db).HandleTamaraWebhookAsync(new() { OrderId = order.SessionId, OrderStatus = "approved" }, $"Bearer {TamaraToken}")).Success);
        await RunJobAsync();
        Assert.Equal((OrderStatuses.Pending, PaymentStatuses.Pending), await StateAsync(order.Id));
        Assert.True((await StoredOrderAsync(order.Id)).StockTaken);
        Assert.Equal(("Active", PaymentStatuses.Pending), await PurchaseStateAsync(purchase.Id));

        if (confirmedLater)
            _gateways.StopRefusing("/authorise");
        else
            AtTamara("expired");
        await RunJobAsync();

        Assert.Equal(
            confirmedLater ? (OrderStatuses.Paid, PaymentStatuses.Paid) : (OrderStatuses.Cancelled, PaymentStatuses.Rejected),
            await StateAsync(order.Id));
        Assert.Equal(confirmedLater, (await StoredOrderAsync(order.Id)).StockTaken);
        Assert.Equal(
            confirmedLater ? ("Active", ServicePayments.Approved) : ("Cancelled", PaymentStatuses.Rejected),
            await PurchaseStateAsync(purchase.Id));

        void AtTamara(string status)
        {
            Answers(Tamara, order.Id.ToString(), status, order.OrderTotal, order.SessionId);
            Answers(Tamara, purchase.Id.ToString(), status, purchase.AmountPaid, purchase.SessionId);
        }

        async Task RunJobAsync()
        {
            await using var own = _fixture.CreateContext();
            await Payments(own).VerifyPendingPaymentsAsync();
        }
    }

    /// <summary>The webhook and the customer arrive together: Tamara refuses the second confirmation.</summary>
    [Fact]
    public async Task A_payment_that_was_confirmed_in_the_same_moment_is_paid()
    {
        await using var db = _fixture.CreateContext();
        var (order, _, _) = await OrderAsync(db, Tamara);
        order.SessionId = order.PaymentIntentId = $"tm-{order.Id}";
        await db.SaveChangesAsync();
        Answers(Tamara, order.Id.ToString(), "approved", order.OrderTotal, order.SessionId);
        _gateways.HoldPath = "/authorise";

        var answer = Payments(db).CompleteAsync(order.Id, null, "guest");
        await _gateways.Held.Task.WaitAsync(TimeSpan.FromSeconds(20));
        Answers(Tamara, order.Id.ToString(), "authorised", order.OrderTotal, order.SessionId);
        _gateways.Release.TrySetResult();

        Assert.True((await answer).IsPaid);
        Assert.Equal((OrderStatuses.Paid, PaymentStatuses.Paid), await StateAsync(order.Id));
    }

    // ---- service purchases that were not paid, or late

    [Theory]
    [InlineData(Geidea, "Failed", "Success")]
    [InlineData(Tamara, "declined", "approved")]
    public async Task A_service_payment_that_failed_gives_the_promo_code_back_until_it_is_paid_after_all(
        string gateway, string failed, string paid)
    {
        await using var db = _fixture.CreateContext();
        var purchase = await PurchaseAsync(db, gateway);
        await StartAsync(db, purchase);
        purchase.SessionId = $"tm-{purchase.Id}";
        var promo = await UsePromoAsync(db, purchase);
        Assert.Equal(1, await UsesAsync(promo));

        Answers(gateway, purchase.GatewayReference!, failed, purchase.AmountPaid, purchase.SessionId);
        await ReportAsync();
        Assert.Equal(("Cancelled", PaymentStatuses.Rejected), await PurchaseStateAsync(purchase.Id));
        Assert.Equal(0, await UsesAsync(promo));

        Answers(gateway, purchase.GatewayReference!, paid, purchase.AmountPaid, purchase.SessionId);
        await ReportAsync();
        Assert.Equal(("Active", ServicePayments.Approved), await PurchaseStateAsync(purchase.Id));
        Assert.Equal(1, await UsesAsync(promo));

        async Task ReportAsync()
        {
            await using var own = _fixture.CreateContext();
            if (gateway == Geidea)
                await Payments(own).HandleServiceGeideaCallbackAsync(purchase.Id);
            else
                Assert.True((await Payments(own).HandleTamaraWebhookAsync(new() { OrderId = purchase.SessionId }, $"Bearer {TamaraToken}")).Success);
        }
    }

    [Fact]
    public async Task A_late_payment_does_not_reopen_a_service_that_staff_cancelled()
    {
        await using var db = _fixture.CreateContext();
        var purchase = await PurchaseAsync(db, Tabby);
        await StartAsync(db, purchase);
        purchase.Status = "Cancelled";
        await db.SaveChangesAsync();
        Answers(Tabby, purchase.GatewayReference!, "AUTHORIZED", purchase.AmountPaid);

        Assert.True((await Payments(db).CompleteServicePurchaseAsync(purchase.Id)).IsPaid);

        Assert.Equal(("Cancelled", ServicePayments.Approved), await PurchaseStateAsync(purchase.Id));
    }

    // ---- PAY-32: staff cancel an order while the customer still has the payment page open

    [Theory]
    [InlineData(Geidea, "InProgress", "Success", "Success")]
    [InlineData(Tamara, "new", "approved", "authorised")]
    [InlineData(Tabby, "CREATED", "AUTHORIZED", "AUTHORIZED")]
    public async Task A_payment_for_an_order_staff_cancelled_can_be_refunded(string gateway, string open, string paid, string confirmed)
    {
        await using var db = _fixture.CreateContext();
        var (order, items, request) = await OrderAsync(db, gateway);
        await Payments(db).InitiateAsync(order, items, request);
        Answers(gateway, order.Id.ToString(), open, order.OrderTotal);
        // Nothing is paid yet, so the gateway has nothing to cancel.
        foreach (var cancel in new[] { "/cancel", "/close" })
            _gateways.Refuse(cancel, 409, new { message = "Not now" });
        await StaffAsync(staff => staff.CancelOrderAsync(order.Id));
        Assert.Equal((OrderStatuses.Cancelled, PaymentStatuses.Cancelled), await StateAsync(order.Id));
        Assert.Equal("Only paid orders can be refunded.", (await Assert.ThrowsAsync<InvalidOperationException>(RefundAsync)).Message);
        var stock = await StockAsync();

        Answers(gateway, order.Id.ToString(), paid, order.OrderTotal);
        foreach (var _ in Enumerable.Range(0, 2))
        {
            await using var page = _fixture.CreateContext();
            var answer = await Payments(page).CompleteAsync(order.Id, null, "guest");
            Assert.Equal(
                (true, OrderStatuses.Cancelled, PaymentStatuses.Paid, "This order was cancelled before the payment arrived. The payment will be refunded."),
                (answer.IsPaid, answer.OrderStatus, answer.PaymentStatus, answer.Message));
        }

        foreach (var cancel in new[] { "/cancel", "/close" })
            _gateways.StopRefusing(cancel);
        Answers(gateway, order.Id.ToString(), confirmed, order.OrderTotal);
        await RefundAsync();

        Assert.Equal((OrderStatuses.Refunded, PaymentStatuses.Refunded), await StateAsync(order.Id));
        Assert.Equal(stock, await StockAsync());
        Assert.Contains(_gateways.Paths, p => p.EndsWith(gateway switch { Geidea => "/direct/refund", Tamara => "/cancel", _ => "/close" }));
        await ForgetGeideaPaymentAsync(order.Id);

        Task RefundAsync() => StaffAsync(staff => staff.RefundOrderAsync(order.Id, new() { RefundAmount = order.OrderTotal, Restock = true }));

        async Task<int> StockAsync()
        {
            await using var own = _fixture.CreateContext();
            return await own.Products.Where(p => p.Id == items[0].ProductId).Select(p => p.StockQuantity).SingleAsync();
        }
    }

    /// <summary>What Geidea and Tamara report by themselves counts as well, when the customer does not come back.</summary>
    [Theory]
    [InlineData(Geidea, "Success")]
    [InlineData(Tamara, "approved")]
    public async Task A_late_payment_is_also_recorded_from_the_gateways_own_message(string gateway, string paid)
    {
        await using var db = _fixture.CreateContext();
        var (order, _, _) = await OrderAsync(db, gateway);
        order.SessionId = order.PaymentIntentId = $"late-{order.Id}";
        order.OrderStatus = OrderStatuses.Cancelled;
        order.PaymentStatus = PaymentStatuses.Cancelled;
        await db.SaveChangesAsync();
        Answers(gateway, order.Id.ToString(), paid, order.OrderTotal, order.SessionId);

        if (gateway == Geidea)
            await Payments(db).HandleGeideaCallbackAsync(order.Id);
        else
            await Payments(db).HandleTamaraWebhookAsync(new() { OrderId = order.SessionId, OrderStatus = paid }, $"Bearer {TamaraToken}");

        Assert.Equal((OrderStatuses.Cancelled, PaymentStatuses.Paid), await StateAsync(order.Id));
        await ForgetGeideaPaymentAsync(order.Id);
    }

    /// <summary>Closed without taking anything, by staff or by the gateway: nobody paid, so there is no alert.</summary>
    [Theory]
    [InlineData(Geidea, "Cancelled")]
    [InlineData(Tamara, "canceled")]
    [InlineData(Tabby, "CLOSED")]
    public async Task A_cancelled_payment_is_not_a_late_payment(string gateway, string status)
    {
        await using var db = _fixture.CreateContext();
        var (order, _, _) = await WaitingOrderAsync(db, gateway);
        order.OrderStatus = OrderStatuses.Cancelled;
        order.PaymentStatus = PaymentStatuses.Cancelled;
        await db.SaveChangesAsync();
        Answers(gateway, order.Id.ToString(), status, order.OrderTotal, "waiting");
        if (gateway == Tabby)
            _gateways.Tabby("waiting", status, order.OrderTotal, order.Id.ToString(), isCaptured: false);

        Assert.False((await Payments(db).CompleteAsync(order.Id, null, "guest")).IsPaid);

        Assert.Equal((OrderStatuses.Cancelled, PaymentStatuses.Cancelled), await StateAsync(order.Id));
        await ForgetGeideaPaymentAsync(order.Id);
    }

    // ---- connections

    /// <summary>A new connection for every question costs each customer several round trips.</summary>
    [Theory]
    [InlineData(Geidea)]
    [InlineData(Tamara)]
    [InlineData(Tabby)]
    public async Task Different_customers_use_the_same_connection(string gateway)
    {
        await using var db = _fixture.CreateContext();
        var (order, _, _) = await WaitingOrderAsync(db, gateway);
        await using var app = Services(db);

        for (var i = 0; i < 3; i++)
        {
            await using var request = app.CreateAsyncScope();
            await request.ServiceProvider.GetRequiredService<IPaymentService>().CompleteAsync(order.Id, null, "guest");
        }

        Assert.True(_gateways.Calls.Count >= 3);
        Assert.Single(_gateways.Calls.Select(c => c.Connection).Distinct());
    }

    [Theory]
    [InlineData(Geidea, "/direct/order")]
    [InlineData(Tamara, "/orders/")]
    [InlineData(Tabby, "/payments/")]
    public async Task A_customer_who_leaves_ends_the_question_and_changes_nothing(string gateway, string path)
    {
        await using var db = _fixture.CreateContext();
        var (order, _, _) = await WaitingOrderAsync(db, gateway);
        _gateways.HoldPath = path;
        using var page = new CancellationTokenSource();

        var question = Payments(db).CompleteAsync(order.Id, null, "guest", page.Token);
        await _gateways.Held.Task.WaitAsync(TimeSpan.FromSeconds(20));
        await page.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => question.WaitAsync(TimeSpan.FromSeconds(20)));
        Assert.Equal((OrderStatuses.Pending, PaymentStatuses.Pending), await StateAsync(order.Id));
    }

    // ---- helpers

    /// <summary>An order whose payment was started, and nobody has paid it yet.</summary>
    private async Task<(OrderHeader Order, IReadOnlyList<CartItemDto> Items, CreateOrderRequest Request)> WaitingOrderAsync(
        AppDbContext db, string gateway)
    {
        var started = await OrderAsync(db, gateway);
        started.Order.SessionId = started.Order.PaymentIntentId = "waiting";
        await db.SaveChangesAsync();
        Answers(
            gateway, started.Order.Id.ToString(), gateway == Tabby ? "CREATED" : gateway == Tamara ? "new" : "InProgress",
            started.Order.OrderTotal, "waiting");
        return started;
    }

    private static async Task<int> UsePromoAsync(AppDbContext db, ServicePurchase purchase)
    {
        var promo = new PromoCode
        {
            Code = $"S{purchase.Id}", Description = "Test", DiscountType = DiscountType.FixedAmount, DiscountValue = 29.75m, UsageLimit = 1,
            StartDate = DateTime.UtcNow.AddDays(-1), EndDate = DateTime.UtcNow.AddDays(1), IsActive = true, CreatedDate = DateTime.UtcNow
        };
        db.PromoCodes.Add(promo);
        await db.SaveChangesAsync();
        purchase.PromoCodeId = promo.Id;
        await db.SaveChangesAsync();
        Assert.True(await TestPayments.Create(db).GetRequiredService<IPromoCodeService>().RecordUsageAsync(
            promo.Id, PromoUse.ForService(purchase.Id), new PromoCustomer(null, purchase.GuestEmail)));
        return promo.Id;
    }

    private async Task<int> UsesAsync(int promoId)
    {
        await using var db = _fixture.CreateContext();
        return (await db.PromoCodes.AsNoTracking().SingleAsync(p => p.Id == promoId)).TimesUsed;
    }

    private async Task<(string?, string?)> PurchaseStateAsync(int id)
    {
        var purchase = await StoredPurchaseAsync(id);
        return (purchase.Status, purchase.PaymentStatus);
    }

    private void Answers(string gateway, string reference, string status, decimal amount, string? id = null)
    {
        switch (gateway)
        {
            case Geidea: _gateways.Geidea(reference, status, amount, id ?? "geidea-order"); break;
            case Tamara: _gateways.Tamara(id ?? GatewayStandIn.TamaraOrder, status, amount, reference); break;
            default: _gateways.Tabby(id ?? GatewayStandIn.TabbyPayment, status, amount, reference); break;
        }
    }

    /// <summary>Compares the one request that was sent with the file in GatewayRequests.</summary>
    private void AssertSent(string name, params (int Id, string Name)[] ids)
    {
        var call = Assert.Single(_gateways.Calls);
        var body = JsonSerializer.Serialize(
            new { call.Method, call.Path, call.Authorization, call.Body },
            new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        foreach (var (id, replacement) in ids)
            body = body.Replace((900_000_000 + id).ToString(), "REFERENCE").Replace(id.ToString(), replacement);
        body = Regex.Replace(body, "(\"(?:timestamp|signature|updated_at)\": )\"[^\"]+\"", "$1\"(made at that moment)\"");
        body = Regex.Replace(body, "token=[^\"&]+", "token=(of the guest)");

        using var reader = new StreamReader(GetType().Assembly.GetManifestResourceStream($"GatewayRequests.{name}.json")
            ?? throw new InvalidOperationException($"GatewayRequests/{name}.json is missing. Sent:\n{body}"));
        Assert.Equal(reader.ReadToEnd().ReplaceLineEndings().Trim(), body.ReplaceLineEndings());
    }

    private async Task<(OrderHeader Order, IReadOnlyList<CartItemDto> Items, CreateOrderRequest Request)> OrderAsync(
        AppDbContext db, string gateway, int minutesOld = 0)
    {
        await UseHighNumbersAsync(db);
        var tag = Guid.NewGuid().ToString("N")[..8];
        var category = new Category { Name = tag };
        var brand = new Brand { Name = tag };
        Product[] products =
        [
            new() { Title = "Whey protein", Description = "", StockQuantity = 8, Price = 150, Category = category, Brand = brand },
            new() { Title = "Shaker", Description = "", StockQuantity = 9, Price = 48.5m, Category = category, Brand = brand }
        ];
        db.Products.AddRange(products);
        await db.SaveChangesAsync();

        var order = new OrderHeader
        {
            Name = "Mona Al Ali", PhoneNumber = "+971501234567", Email = "mona@example.test", StreetAddress = "12 Palm Street",
            City = "Dubai", State = "Dubai", PostalCode = "", OrderDate = DateTime.UtcNow.AddMinutes(-minutesOld),
            OrderTotal = 353.50m, OrderSubtotal = 348.50m, DiscountAmount = 20m, PaymentMethod = gateway,
            PaymentStatus = PaymentStatuses.Pending, OrderStatus = OrderStatuses.Pending, StockTaken = true,
            Details =
            {
                new OrderDetail { ProductId = products[0].Id, Count = 2, Price = 150 },
                new OrderDetail { ProductId = products[1].Id, Count = 1, Price = 48.5m }
            }
        };
        db.OrderHeaders.Add(order);
        await db.SaveChangesAsync();

        CartItemDto[] items =
        [
            new()
            {
                LineId = "1", ProductId = products[0].Id, Title = "Whey protein", Slug = "whey", ImageUrl = "/images/whey.webp",
                Quantity = 2, UnitPrice = 150m, LineTotal = 300m, InStock = true
            },
            new()
            {
                LineId = "2", ProductId = products[1].Id, Title = "Shaker", Slug = "shaker", ImageUrl = "",
                Quantity = 1, UnitPrice = 48.50m, LineTotal = 48.50m, InStock = true
            }
        ];
        return (order, items, new CreateOrderRequest
        {
            Name = order.Name, Email = "mona@example.test", PhoneNumber = "+971501234567", StreetAddress = "12 Palm Street", CityId = 1,
            PaymentMethod = gateway
        });
    }

    private async Task<ServicePurchase> PurchaseAsync(AppDbContext db, string gateway, int minutesOld = 0)
    {
        await UseHighNumbersAsync(db);
        var purchase = new ServicePurchase
        {
            ServiceSubscription = new ServiceSubscription
            {
                Title = "Diet plan", TitleAr = "خطة", Description = "Four weeks", DescriptionAr = "", Price = 300, ImageUrl = "https://cdn.test/plan.webp"
            },
            GuestName = "Omar", GuestEmail = "omar@example.test", TotalAmount = 300, AmountPaid = 270.25m, DiscountAmount = 29.75m,
            PaymentStatus = PaymentStatuses.Pending, Status = "Active", PurchaseDate = DateTime.UtcNow.AddMinutes(-minutesOld),
            PaymentIntentId = gateway
        };
        db.ServicePurchases.Add(purchase);
        await db.SaveChangesAsync();
        return purchase;
    }

    private Task<PaymentInitiationResult> StartAsync(AppDbContext db, ServicePurchase purchase) =>
        Payments(db).InitiateServicePurchaseAsync(purchase, purchase.ServiceSubscription!, new CreateServicePurchaseRequest
        {
            Name = "Omar", Email = "omar@example.test", PhoneNumber = "0501234567", PaymentMethod = purchase.PaymentIntentId!
        });

    /// <summary>Numbers that appear nowhere else in a request, so they can be replaced by a name.</summary>
    private static Task UseHighNumbersAsync(AppDbContext db) => db.Database.ExecuteSqlRawAsync("""
        IF NOT EXISTS (SELECT 1 FROM orderHeaders WHERE Id >= 710000) DBCC CHECKIDENT ('orderHeaders', RESEED, 710000);
        IF NOT EXISTS (SELECT 1 FROM ServicePurchases WHERE Id >= 820000) DBCC CHECKIDENT ('ServicePurchases', RESEED, 820000);
        IF NOT EXISTS (SELECT 1 FROM Products WHERE Id >= 330000) DBCC CHECKIDENT ('Products', RESEED, 330000);
        IF NOT EXISTS (SELECT 1 FROM ServiceSubscriptions WHERE Id >= 440000) DBCC CHECKIDENT ('ServiceSubscriptions', RESEED, 440000);
        """);

    /// <summary>One Geidea payment pays for one thing only, and every test uses the same id.</summary>
    private async Task ForgetGeideaPaymentAsync(int id)
    {
        await using var db = _fixture.CreateContext();
        await db.OrderHeaders.Where(o => o.Id == id).ExecuteUpdateAsync(s => s.SetProperty(o => o.GatewayOrderId, (string?)null));
        await db.ServicePurchases.Where(p => p.Id == id).ExecuteUpdateAsync(s => s.SetProperty(p => p.GatewayOrderId, (string?)null));
    }

    private async Task<OrderHeader> StoredOrderAsync(int id)
    {
        await using var db = _fixture.CreateContext();
        return await db.OrderHeaders.AsNoTracking().SingleAsync(o => o.Id == id);
    }

    private async Task<ServicePurchase> StoredPurchaseAsync(int id)
    {
        await using var db = _fixture.CreateContext();
        return await db.ServicePurchases.AsNoTracking().SingleAsync(p => p.Id == id);
    }

    private async Task<(string?, string?)> StateAsync(int id)
    {
        var order = await StoredOrderAsync(id);
        return (order.OrderStatus, order.PaymentStatus);
    }

    private async Task StaffAsync(Func<AdminOrderActionService, Task> act)
    {
        await using var db = _fixture.CreateContext();
        await using var app = Services(db);
        T Get<T>() where T : notnull => app.GetRequiredService<T>();
        var audit = new OrderAuditTrail(db, Get<IDateTimeProvider>(), new HttpContextAccessor());
        var reversal = new OrderReversal(Get<IInventoryService>(), Get<IPromoCodeService>(), audit, NullLogger<OrderReversal>.Instance);
        var refunds = new OrderRefundService(
            db, Get<IDateTimeProvider>(), Get<IOrderGateway>(), reversal, audit, NullLogger<OrderRefundService>.Instance);
        await act(new AdminOrderActionService(
            db, Get<IDateTimeProvider>(), Get<IPaymentService>(), NoOp<IOrderNotificationService>.Create(), Get<IInventoryService>(),
            Get<IPromoCodeService>(), Get<IOrderGateway>(), refunds, reversal, audit, NullLogger<AdminOrderActionService>.Instance));
    }

    private IPaymentService Payments(AppDbContext db) => Services(db).GetRequiredService<IPaymentService>();

    private ServiceProvider Services(AppDbContext db) => TestPayments.Create(db, with => with
        .AddSingleton(MsOptions.Create(new GeideaSettings
        {
            BaseUrl = _gateways.Url, MerchantPublicKey = "00000000-0000-0000-0000-000000000000", MerchantApiPassword = "geidea-password"
        }))
        .AddSingleton(MsOptions.Create(new TamaraSettings { BaseUrl = _gateways.Url, ApiToken = "tamara-api-token", NotificationToken = TamaraToken }))
        .AddSingleton(MsOptions.Create(new TappySettings
        {
            BaseUrl = _gateways.Url, ApiKey = "tabby-public-key", MerchantId = "tabby-secret-key", MerchantCode = "tabby-shop"
        }))
        .AddSingleton(MsOptions.Create(new AppUrlOptions { PublicApiBaseUrl = "https://api.test/", FrontendBaseUrl = "https://shop.test/" })));
}
