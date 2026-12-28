using System.Text.Encodings.Web;
using System.Text.Json;
using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Domain.Catalogue;
using IdealWeightNutrition.Domain.Checkout;
using IdealWeightNutrition.Domain.Constants;
using IdealWeightNutrition.Infrastructure.Persistence;
using IdealWeightNutrition.Infrastructure.Services;
using IdealWeightNutrition.Utility;
using Microsoft.Extensions.DependencyInjection;
using MsOptions = Microsoft.Extensions.Options.Options;

namespace IdealWeightNutrition.Application.Tests.Payments;

/// <summary>What Tabby and Tamara are asked when staff ship, cancel or refund an order, and what staff are told.</summary>
[Trait("Category", "Database")]
public sealed class GatewayStaffDatabaseTests : IClassFixture<LocalDbFixture>, IDisposable
{
    private const string Tabby = PaymentMethods.Tabby;
    private const string Tamara = PaymentMethods.Tamara;

    private readonly LocalDbFixture _fixture;
    private readonly GatewayStandIn _gateways = new();

    public GatewayStaffDatabaseTests(LocalDbFixture fixture) => _fixture = fixture;

    public void Dispose() => _gateways.Dispose();

    // ---- shipping: Tamara only pays for what was captured

    [Fact]
    public async Task Shipping_captures_the_payment_at_tamara()
    {
        await using var db = _fixture.CreateContext();
        var order = await OrderAsync(db, Tamara, "authorised");

        Assert.Equal("Tamara payment captured (tamara-capture).", await ShipAsync(db, order));

        AssertSent("Tamara-capture", "POST /payments/capture");
    }

    [Theory]
    [InlineData("fully_captured", "Tamara payment was already captured.")]
    [InlineData("partially_refunded", "Tamara payment was already captured.")]
    [InlineData("canceled", null)]
    [InlineData("declined", null)]
    [InlineData("expired", null)]
    public async Task An_order_is_captured_once_and_never_without_a_payment(string atTamara, string? note)
    {
        await using var db = _fixture.CreateContext();
        var order = await OrderAsync(db, Tamara, atTamara);

        if (note is not null)
        {
            Assert.Equal(note, await ShipAsync(db, order));
        }
        else
        {
            var refusal = await Assert.ThrowsAsync<InvalidOperationException>(() => ShipAsync(db, order));
            Assert.StartsWith($"Tamara reports this order as \"{atTamara}\", so it cannot be shipped.", refusal.Message);
        }

        Assert.DoesNotContain("POST /payments/capture", _gateways.Paths);
    }

    [Fact]
    public async Task An_order_is_not_shipped_when_tamara_refuses_the_capture()
    {
        await using var db = _fixture.CreateContext();
        var order = await OrderAsync(db, Tamara, "authorised");
        _gateways.Refuse("/payments/capture", 400, TamaraError("capture_amount_too_high", "The amount is too high"));

        var refusal = await Assert.ThrowsAsync<InvalidOperationException>(() => ShipAsync(db, order));

        Assert.StartsWith("Tamara payment capture failed, so the order was not shipped: ", refusal.Message);
        Assert.Contains("capture_amount_too_high", refusal.Message);
    }

    [Theory]
    [InlineData(Tabby, PaymentStatuses.Paid)]
    [InlineData(Tamara, PaymentStatuses.Pending)]
    public async Task Other_orders_need_no_capture(string gateway, string paymentStatus)
    {
        await using var db = _fixture.CreateContext();
        var order = await OrderAsync(db, gateway, "authorised");
        order.PaymentStatus = paymentStatus;

        Assert.Null(await ShipAsync(db, order));
        Assert.Empty(_gateways.Calls);
    }

    // ---- cancelling

    [Theory]
    [InlineData("authorised", true, false, "Cancelled with Tamara.", 1)]
    [InlineData("canceled", true, false, "Cancelled with Tamara.", 0)]
    [InlineData("declined", true, false, "This payment is no longer open at Tamara.", 0)]
    [InlineData("expired", true, false, "This payment is no longer open at Tamara.", 0)]
    [InlineData("approved", false, false, "Tamara cancellation failed: Order cannot be cancelled. Current status: approved.", 0)]
    [InlineData("fully_captured", false, true, "Tamara has already captured this payment (the order shipped). Use a refund instead of cancelling.", 0)]
    [InlineData("fully_refunded", false, true, "Tamara has already captured this payment (the order shipped). Use a refund instead of cancelling.", 0)]
    public async Task Cancelling_depends_on_what_tamara_did_already(string atTamara, bool ok, bool blocking, string message, int cancels)
    {
        await using var db = _fixture.CreateContext();
        var order = await OrderAsync(db, Tamara, atTamara);

        var result = await Gateway(db).CancelAsync(order, CancellationToken.None);

        Assert.Equal((ok, blocking), (result.Ok, result.Blocking));
        Assert.StartsWith(message, result.Message);
        Assert.Equal(cancels, _gateways.Paths.Count(p => p == "POST /orders/tamara-order/cancel"));
        if (cancels > 0)
            AssertSent("Tamara-cancel", "POST /orders/tamara-order/cancel");
    }

    [Fact]
    public async Task Tamara_can_refuse_a_cancellation()
    {
        await using var db = _fixture.CreateContext();
        var order = await OrderAsync(db, Tamara, "authorised");
        _gateways.Refuse("/cancel", 409, TamaraError("transition_not_allowed", "The order cannot be canceled"));

        var result = await Gateway(db).CancelAsync(order, CancellationToken.None);

        Assert.Equal((false, false), (result.Ok, result.Blocking));
        Assert.StartsWith(
            "Tamara cancellation failed: Order cannot be cancelled. The order is in a state that does not allow cancellation.", result.Message);
        Assert.Contains("transition_not_allowed", result.Message);
    }

    [Theory]
    [InlineData("AUTHORIZED", true, false, "Cancelled with Tabby.", 1)]
    [InlineData("CREATED", true, false, "Cancelled with Tabby.", 1)]
    [InlineData("CLOSED", false, true, "Tabby has already taken this payment. Refund the order instead of cancelling it.", 0)]
    [InlineData("EXPIRED", true, false, "This payment is no longer open at Tabby.", 0)]
    public async Task Cancelling_depends_on_what_tabby_did_already(string atTabby, bool ok, bool blocking, string message, int closed)
    {
        await using var db = _fixture.CreateContext();
        var order = await OrderAsync(db, Tabby, atTabby);

        Assert.Equal((ok, blocking, message), await Gateway(db).CancelAsync(order, CancellationToken.None));

        Assert.Equal(closed, _gateways.Paths.Count(p => p.StartsWith("POST")));
        if (closed > 0)
            AssertSent("Tabby-cancel", "POST /api/v2/payments/tabby-payment/close");
    }

    [Fact]
    public async Task Tabby_can_refuse_a_cancellation()
    {
        await using var db = _fixture.CreateContext();
        var order = await OrderAsync(db, Tabby, "AUTHORIZED");
        _gateways.Refuse("/close", 400, new { status = "error", error = "already closed" });

        Assert.Equal(
            (false, false, "Tabby cancellation failed: already closed (Status: BadRequest)"),
            await Gateway(db).CancelAsync(order, CancellationToken.None));
    }

    /// <summary>Tabby calls it CLOSED, like a payment it has taken.</summary>
    [Fact]
    public async Task A_payment_that_was_cancelled_at_tabby_never_counts_as_paid()
    {
        await using var db = _fixture.CreateContext();
        var order = await OrderAsync(db, Tabby, "AUTHORIZED");
        await Gateway(db).CancelAsync(order, CancellationToken.None);
        order.PaymentStatus = PaymentStatuses.Pending;
        order.OrderStatus = OrderStatuses.Pending;
        await db.SaveChangesAsync();

        Assert.False((await Services(db).GetRequiredService<IPaymentService>().CompleteAsync(order.Id, null, null)).IsPaid);

        Assert.Equal((true, false, "This payment is no longer open at Tabby."), await Gateway(db).CancelAsync(order, CancellationToken.None));
    }

    /// <summary>Money that may have moved has to be written down, whoever is still watching.</summary>
    [Theory]
    [InlineData(Tabby, "AUTHORIZED", "/close")]
    [InlineData(Tamara, "authorised", "/cancel")]
    [InlineData(Tamara, "authorised", "/payments/capture")]
    public async Task What_was_sent_is_waited_for_even_when_staff_leave_the_page(string gateway, string state, string path)
    {
        await using var db = _fixture.CreateContext();
        var order = await OrderAsync(db, gateway, state);
        _gateways.HoldPath = path;
        using var page = new CancellationTokenSource();

        var answer = path == "/payments/capture"
            ? Gateway(db).CaptureOnShippingAsync(order, "Aramex", DateTime.UtcNow, page.Token)
            : CancelAsync();
        await _gateways.Held.Task.WaitAsync(TimeSpan.FromSeconds(20));
        await page.CancelAsync();
        await Task.Delay(150);
        Assert.False(answer.IsCompleted);
        _gateways.Release.SetResult();

        Assert.Contains(gateway, await answer);

        async Task<string?> CancelAsync() => (await Gateway(db).CancelAsync(order, page.Token)) is { Ok: true } done ? done.Message : null;
    }

    // ---- refunds

    [Theory]
    [InlineData(Tamara, "fully_captured", "tamara-refund", "POST /merchants/orders/tamara-order/refund")]
    [InlineData(Tabby, "CLOSED", "tabby-refund", "POST /api/v2/payments/tabby-payment/refunds")]
    public async Task A_refund_is_sent_like_this(string gateway, string state, string refundId, string path)
    {
        await using var db = _fixture.CreateContext();
        var order = await OrderAsync(db, gateway, state);

        var refund = await Gateway(db).RefundAsync(order, Refund(12.5m, "Damaged box"), wholeOrder: false);

        Assert.Equal(new GatewayRefund(GatewayRefundOutcome.Sent, refundId), refund);
        AssertSent($"{gateway}-refund", path);
    }

    [Theory]
    [InlineData(Tamara, "authorised", false, nameof(GatewayRefundOutcome.Refused), 0)] // part of an amount that was never taken
    [InlineData(Tamara, "authorised", true, nameof(GatewayRefundOutcome.Sent), 1)]     // all of it: the payment is cancelled
    [InlineData(Tabby, "AUTHORIZED", false, nameof(GatewayRefundOutcome.Refused), 0)]
    [InlineData(Tabby, "AUTHORIZED", true, nameof(GatewayRefundOutcome.Sent), 1)]
    public async Task A_payment_that_was_not_taken_yet_cannot_be_given_back(
        string gateway, string state, bool wholeOrder, string outcome, int cancels)
    {
        await using var db = _fixture.CreateContext();
        var order = await OrderAsync(db, gateway, state);

        var refund = await Gateway(db).RefundAsync(order, Refund(wholeOrder ? order.OrderTotal : 10), wholeOrder);

        Assert.Equal(outcome, refund.Outcome.ToString());
        Assert.Equal(cancels, _gateways.Paths.Count(p => p.EndsWith("/cancel") || p.EndsWith("/close")));
        Assert.DoesNotContain(_gateways.Paths, p => p.EndsWith("/refund") || p.EndsWith("/refunds"));
    }

    [Fact]
    public async Task Without_tabbys_secret_key_nothing_is_sent()
    {
        await using var db = _fixture.CreateContext();
        var order = await OrderAsync(db, Tabby, "CLOSED");

        var refund = await Gateway(db, tabbyKey: "").RefundAsync(order, Refund(10), wholeOrder: false);

        Assert.Equal(GatewayRefundOutcome.Refused, refund.Outcome);
        Assert.Contains("secret key", refund.Message);
        Assert.Empty(_gateways.Calls);
    }

    [Theory]
    [InlineData(Tamara, 400, "refund_amount_greater_than_remaining_captured_amount", nameof(GatewayRefundOutcome.Refused),
        "The refund amount exceeds the remaining refundable amount. This order may have already been partially refunded.")]
    [InlineData(Tamara, 400, "invalid_comment", nameof(GatewayRefundOutcome.Refused), "invalid_comment")]
    [InlineData(Tamara, 500, null, nameof(GatewayRefundOutcome.Unknown), null)]
    [InlineData(Tabby, 400, "amount is too high", nameof(GatewayRefundOutcome.Refused), "Tabby refused the refund: amount is too high (Status: BadRequest)")]
    [InlineData(Tabby, 503, "try later", nameof(GatewayRefundOutcome.Unknown), null)]
    [InlineData(Tabby, 200, null, nameof(GatewayRefundOutcome.Unknown), null)] // no answer that says anything
    public async Task Staff_can_tell_a_refused_refund_from_an_unclear_one(
        string gateway, int status, string? reason, string outcome, string? message)
    {
        await using var db = _fixture.CreateContext();
        var order = await OrderAsync(db, gateway, gateway == Tamara ? "fully_captured" : "CLOSED");
        object answer = gateway == Tabby ? reason is null ? "maintenance" : new { status = "error", error = reason }
            : reason is null ? new { message = "Something went wrong" }
            : TamaraError(reason, "Refused");
        _gateways.Refuse(gateway == Tamara ? "/refund" : "/refunds", status, answer);

        var refund = await Gateway(db).RefundAsync(order, Refund(10), wholeOrder: false);

        Assert.Equal(outcome, refund.Outcome.ToString());
        if (message is not null)
            Assert.Contains(message, refund.Message);
        Assert.DoesNotContain("Tamara.Net", refund.Message);
    }

    // ---- helpers

    private static OrderRefund Refund(decimal amount, string? reason = null) => new() { Id = 7, Amount = amount, Reason = reason };

    private static object TamaraError(string code, string message) => new { message, errors = new[] { new { error_code = code } } };

    /// <summary>A paid order of two products with a discount, and what the gateway says about its payment.</summary>
    private async Task<OrderHeader> OrderAsync(AppDbContext db, string gateway, string state)
    {
        var tag = Guid.NewGuid().ToString("N")[..8];
        var category = new Category { Name = tag };
        var brand = new Brand { Name = tag };
        Product[] products =
        [
            new() { Title = "Whey protein", Description = "", Price = 150, Category = category, Brand = brand },
            new() { Title = "Shaker", Description = "", Price = 48.5m, Category = category, Brand = brand }
        ];
        db.Products.AddRange(products);
        await db.SaveChangesAsync();

        var order = new OrderHeader
        {
            Name = "Mona Al Ali", PhoneNumber = "+971501234567", Email = "mona@example.test", StreetAddress = "12 Palm Street",
            City = "Dubai", State = "Dubai", PostalCode = "", OrderDate = DateTime.UtcNow, OrderTotal = 353.50m, DiscountAmount = 20m,
            PaymentMethod = gateway, PaymentStatus = PaymentStatuses.Paid, OrderStatus = OrderStatuses.Processing,
            SessionId = gateway == Tabby ? GatewayStandIn.TabbyPayment : "tamara-checkout",
            PaymentIntentId = gateway == Tabby ? null : GatewayStandIn.TamaraOrder,
            Details =
            {
                new OrderDetail { ProductId = products[0].Id, Count = 2, Price = 150 },
                new OrderDetail { ProductId = products[1].Id, Count = 1, Price = 48.5m }
            }
        };
        db.OrderHeaders.Add(order);
        await db.SaveChangesAsync();
        _products = products.Select(p => p.Id).ToArray();

        if (gateway == Tabby)
            _gateways.Tabby(GatewayStandIn.TabbyPayment, state, order.OrderTotal, order.Id.ToString());
        else
            _gateways.Tamara(GatewayStandIn.TamaraOrder, state, order.OrderTotal, order.Id.ToString());
        return order;
    }

    private int[] _products = [];

    private void AssertSent(string name, string path)
    {
        var call = Assert.Single(_gateways.Calls, c => $"{c.Method} {c.Path}" == path);
        var body = JsonSerializer.Serialize(
            new { call.Method, call.Path, call.Authorization, Body = call.Body.ValueKind == JsonValueKind.Undefined ? (JsonElement?)null : call.Body },
            new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        for (var i = 0; i < _products.Length; i++)
            body = body.Replace($"\"{_products[i]}\"", $"\"PRODUCT{i + 1}\"");

        using var reader = new StreamReader(GetType().Assembly.GetManifestResourceStream($"GatewayRequests.{name}.json")
            ?? throw new InvalidOperationException($"GatewayRequests/{name}.json is missing. Sent:\n{body}"));
        Assert.Equal(reader.ReadToEnd().ReplaceLineEndings().Trim(), body.ReplaceLineEndings());
    }

    private Task<string?> ShipAsync(AppDbContext db, OrderHeader order) =>
        Gateway(db).CaptureOnShippingAsync(order, "Aramex", new DateTime(2026, 12, 20, 9, 30, 0, DateTimeKind.Utc), CancellationToken.None);

    private IOrderGateway Gateway(AppDbContext db, string tabbyKey = "tabby-secret-key") =>
        Services(db, tabbyKey).GetRequiredService<IOrderGateway>();

    private ServiceProvider Services(AppDbContext db, string tabbyKey = "tabby-secret-key") => TestPayments.Create(db, with => with
        .AddSingleton(MsOptions.Create(new TamaraSettings { BaseUrl = _gateways.Url, ApiToken = "tamara-api-token" }))
        .AddSingleton(MsOptions.Create(new TappySettings { BaseUrl = _gateways.Url, ApiKey = "tabby-public-key", MerchantId = tabbyKey })));
}
