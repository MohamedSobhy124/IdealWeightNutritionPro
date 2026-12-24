using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Contracts.Services;
using IdealWeightNutrition.Domain.Catalogue;
using IdealWeightNutrition.Domain.Checkout;
using IdealWeightNutrition.Domain.Constants;
using IdealWeightNutrition.Domain.Services;
using IdealWeightNutrition.Infrastructure.Options;
using IdealWeightNutrition.Infrastructure.Persistence;
using IdealWeightNutrition.Infrastructure.Services;
using IdealWeightNutrition.Utility;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using MsOptions = Microsoft.Extensions.Options.Options;

namespace IdealWeightNutrition.Application.Tests.Payments;

/// <summary>The payment job, callbacks, refunds and cancels against a stand-in for Geidea on this computer.</summary>
[Trait("Category", "Database")]
public sealed class PaymentCheckDatabaseTests : IClassFixture<LocalDbFixture>, IDisposable
{
    private readonly LocalDbFixture _fixture;
    private readonly GeideaStandIn _geidea = new();
    private readonly AlertRecorder _alerts = new();
    private readonly TestClock _clock = new();

    public PaymentCheckDatabaseTests(LocalDbFixture fixture) => _fixture = fixture;

    public void Dispose() => _geidea.Dispose();

    [Theory]
    [InlineData(503, "down")]
    [InlineData(404, "<html>404 Not Found</html>")]
    [InlineData(401, "{\"detailedResponseMessage\":\"Authentication failed\"}")]
    public async Task An_outage_never_cancels_an_order_and_tells_staff_once_a_day(int status, string body)
    {
        var order = await OrderAsync(minutesOld: 25);
        _geidea.Fail = (status, body);

        await RunJobAsync();
        Assert.Equal((OrderStatuses.Pending, PaymentStatuses.Pending), await StateAsync(order.Id));
        Assert.Empty(_alerts.For(order.Id)); // two more checks first

        _clock.Now = _clock.Now.AddMinutes(10);
        await RunJobAsync();
        await RunJobAsync();
        Assert.Single(_alerts.For(order.Id));

        _clock.Now = _clock.Now.AddDays(1);
        await RunJobAsync();
        Assert.Equal(2, _alerts.For(order.Id).Count);
        Assert.Equal((OrderStatuses.Pending, PaymentStatuses.Pending), await StateAsync(order.Id));
        Assert.Equal(8, await StockAsync(order.ProductId)); // still held

        // The provider is back: the customer had paid.
        _geidea.Fail = null;
        _geidea.Pay(order.Id.ToString(), 100, "geidea-" + order.Id);
        await RunJobAsync();
        Assert.Equal((OrderStatuses.Paid, PaymentStatuses.Paid), await StateAsync(order.Id));
        Assert.Equal(8, await StockAsync(order.ProductId));
        await using var db = _fixture.CreateContext();
        Assert.Equal("geidea-" + order.Id, (await db.OrderHeaders.SingleAsync(o => o.Id == order.Id)).GatewayOrderId);
    }

    [Theory]
    [InlineData(null)]          // never started
    [InlineData("InProgress")]  // still not paid after the limit
    [InlineData("Failed")]
    public async Task A_clear_not_paid_still_cancels_and_frees_the_stock(string? status)
    {
        var order = await OrderAsync(minutesOld: 25);
        if (status is not null)
            _geidea.Set(order.Id.ToString(), status, 100, "g-" + order.Id);

        await RunJobAsync();

        Assert.Equal((OrderStatuses.Cancelled, PaymentStatuses.Rejected), await StateAsync(order.Id));
        Assert.Equal(10, await StockAsync(order.ProductId));
    }

    [Theory]
    [InlineData(60)]
    [InlineData(null)]
    public async Task A_payment_with_another_or_no_amount_is_left_for_staff(int? amount)
    {
        var order = await OrderAsync(minutesOld: 60);
        _geidea.Set(order.Id.ToString(), "Success", amount, "g-" + order.Id);

        await CallbackAsync(order.Id);
        await RunJobAsync();

        Assert.Equal((OrderStatuses.Pending, PaymentStatuses.Pending), await StateAsync(order.Id));
        Assert.Single(_alerts.For(order.Id));
    }

    [Fact]
    public async Task An_order_payment_does_not_pay_for_a_service_with_the_same_number()
    {
        var order = await OrderAsync(minutesOld: 1);
        var oldPurchase = await PurchaseAsync(order.Id, reference: null);
        _geidea.Pay(order.Id.ToString(), 100, "g-" + order.Id);

        await using (var db = _fixture.CreateContext())
        {
            Assert.False((await Payments(db).CompleteServicePurchaseAsync(oldPurchase)).IsPaid);

            // The same purchase with its own number: only a payment under that number counts.
            var purchase = await db.ServicePurchases.SingleAsync(p => p.Id == oldPurchase);
            purchase.GatewayReference = Infrastructure.Payments.GatewayReference.ForService(purchase.Id);
            await db.SaveChangesAsync();
            Assert.False((await Payments(db).CompleteServicePurchaseAsync(oldPurchase)).IsPaid);

            await CallbackAsync(order.Id);
            Assert.Equal((OrderStatuses.Paid, PaymentStatuses.Paid), await StateAsync(order.Id));

            // One Geidea payment cannot be used twice.
            _geidea.Pay(purchase.GatewayReference, 100, "g-" + order.Id);
            Assert.False((await Payments(db).CompleteServicePurchaseAsync(oldPurchase)).IsPaid);

            _geidea.Pay(purchase.GatewayReference, 100, "own-" + order.Id);
            Assert.True((await Payments(db).CompleteServicePurchaseAsync(oldPurchase)).IsPaid);
        }
    }

    [Fact]
    public async Task A_new_service_payment_is_started_under_its_own_number()
    {
        var id = await PurchaseAsync(null, reference: null);
        await using var db = _fixture.CreateContext();
        var purchase = await db.ServicePurchases.Include(p => p.ServiceSubscription).SingleAsync(p => p.Id == id);

        await Payments(db).InitiateServicePurchaseAsync(purchase, purchase.ServiceSubscription!, new CreateServicePurchaseRequest
        {
            Name = "A", Email = "a@example.test", PhoneNumber = "0500000000",
            PaymentMethod = PaymentMethods.Geidea
        });

        var expected = (900_000_000 + id).ToString();
        Assert.Equal(expected, _geidea.Requests.Single(r => r.Path.EndsWith("/direct/session")).Body.GetProperty("merchantReferenceId").GetString());
        Assert.Equal(expected, (await db.ServicePurchases.AsNoTracking().SingleAsync(p => p.Id == id)).GatewayReference);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)] // an order from before the id was saved
    public async Task A_refund_uses_geideas_own_id_and_a_signature(bool idIsSaved)
    {
        var order = await OrderAsync(1, PaymentStatuses.Paid, OrderStatuses.Paid, idIsSaved ? "own-id" : null);
        if (!idIsSaved)
            _geidea.Pay(order.Id.ToString(), 100, "own-id-" + order.Id);

        await using var db = _fixture.CreateContext();
        var entity = await db.OrderHeaders.SingleAsync(o => o.Id == order.Id);
        var refund = await Gateway(db).RefundAsync(entity, 12.5m, wholeOrder: false, "reason");

        Assert.Equal(GatewayRefundOutcome.Sent, refund.Outcome);
        var sent = _geidea.Requests.Single(r => r.Path == "/pgw/api/v2/direct/refund").Body;
        var id = idIsSaved ? "own-id" : "own-id-" + order.Id;
        Assert.Equal(id, sent.GetProperty("orderId").GetString());
        Assert.Equal(12.50m, sent.GetProperty("refundAmount").GetDecimal());
        Assert.Equal(
            GeideaHelper.GenerateRefundSignature(sent.GetProperty("timestamp").GetString()!, "key", 12.5m, id, "secret"),
            sent.GetProperty("signature").GetString());
        Assert.Equal(id, (await db.OrderHeaders.AsNoTracking().SingleAsync(o => o.Id == order.Id)).GatewayOrderId);
    }

    [Fact]
    public async Task No_refund_is_sent_while_geidea_does_not_confirm_the_payment()
    {
        var order = await OrderAsync(1, PaymentStatuses.Paid, OrderStatuses.Paid);
        _geidea.Fail = (503, "down");

        await using var db = _fixture.CreateContext();
        var refund = await Gateway(db).RefundAsync(await db.OrderHeaders.SingleAsync(o => o.Id == order.Id), 100, true, null);

        Assert.Equal(GatewayRefundOutcome.Refused, refund.Outcome);
        Assert.DoesNotContain(_geidea.Requests, r => r.Path.EndsWith("/refund"));
    }

    [Theory]
    [InlineData("Success", false, true, 0)]     // paid at Geidea: refund instead
    [InlineData("InProgress", true, false, 1)]  // closed with Geidea's own id
    [InlineData(null, true, false, 0)]          // nothing to close
    public async Task Cancelling_asks_geidea_first(string? status, bool ok, bool blocking, int cancels)
    {
        var order = await OrderAsync(1);
        if (status is not null)
            _geidea.Set(order.Id.ToString(), status, 100, "g-" + order.Id);

        await using var db = _fixture.CreateContext();
        var result = await Gateway(db).CancelAsync(await db.OrderHeaders.SingleAsync(o => o.Id == order.Id), CancellationToken.None);

        Assert.Equal((ok, blocking), (result.Ok, result.Blocking));
        var sent = _geidea.Requests.Where(r => r.Path.EndsWith("/cancel")).ToList();
        Assert.Equal(cancels, sent.Count);
        Assert.All(sent, r => Assert.Equal("g-" + order.Id, r.Body.GetProperty("orderId").GetString()));
    }

    [Fact]
    public async Task The_script_adds_the_columns_and_can_run_twice()
    {
        var fixture = new LocalDbFixture();
        await fixture.InitializeAsync();
        try
        {
            await using var db = fixture.CreateContext();
            await db.Database.ExecuteSqlRawAsync("""
                ALTER TABLE orderHeaders DROP COLUMN GatewayOrderId, PaymentCheckAlertAt;
                ALTER TABLE ServicePurchases DROP COLUMN GatewayReference, GatewayOrderId, PaymentCheckAlertAt;
                """);
            Assert.Contains("backend/sql/2026-12-payment-references.sql", await Api.DatabaseInitializer.FindMissingScriptsAsync(db, default));

            await Api.DatabaseInitializer.EnsurePaymentReferencesAsync(db, NullLogger.Instance);
            await Api.DatabaseInitializer.EnsurePaymentReferencesAsync(db, NullLogger.Instance);

            Assert.DoesNotContain("backend/sql/2026-12-payment-references.sql", await Api.DatabaseInitializer.FindMissingScriptsAsync(db, default));
            Assert.Empty(await db.OrderHeaders.ToListAsync());
            Assert.Empty(await db.ServicePurchases.ToListAsync());
        }
        finally
        {
            await fixture.DisposeAsync();
        }
    }

    // ---- helpers

    private async Task<(int Id, int ProductId)> OrderAsync(
        int minutesOld, string payment = PaymentStatuses.Pending, string status = OrderStatuses.Pending, string? gatewayOrderId = null)
    {
        await using var db = _fixture.CreateContext();
        var tag = Guid.NewGuid().ToString("N")[..8];
        var product = new Product
        {
            Title = tag, Description = "", StockQuantity = 8, Category = new Category { Name = tag }, Brand = new Brand { Name = tag }
        };
        db.Products.Add(product);
        await db.SaveChangesAsync();
        var order = new OrderHeader
        {
            Name = tag, PhoneNumber = "0", StreetAddress = "", City = "Dubai", OrderDate = _clock.Now.AddMinutes(-minutesOld),
            OrderTotal = 100, PaymentMethod = PaymentMethods.Geidea, PaymentStatus = payment, OrderStatus = status,
            SessionId = "s", PaymentIntentId = "s", StockTaken = true, GatewayOrderId = gatewayOrderId,
            Details = { new OrderDetail { ProductId = product.Id, Count = 2, Price = 50 } }
        };
        db.OrderHeaders.Add(order);
        await db.SaveChangesAsync();
        return (order.Id, product.Id);
    }

    private async Task<int> PurchaseAsync(int? id, string? reference)
    {
        await using var db = _fixture.CreateContext();
        var service = new ServiceSubscription { Title = "s", TitleAr = "s", Description = "", DescriptionAr = "" };
        db.Add(service);
        await db.SaveChangesAsync();
        var purchase = new ServicePurchase
        {
            ServiceSubscriptionId = service.Id, AmountPaid = 100, TotalAmount = 100, PurchaseDate = _clock.Now,
            PaymentIntentId = PaymentMethods.Geidea, SessionId = "s", GatewayReference = reference
        };
        if (id is null)
        {
            db.Add(purchase);
            await db.SaveChangesAsync();
            return purchase.Id;
        }

        purchase.Id = id.Value;
        db.Add(purchase);
        await using var transaction = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlRawAsync("SET IDENTITY_INSERT ServicePurchases ON");
        await db.SaveChangesAsync();
        await db.Database.ExecuteSqlRawAsync("SET IDENTITY_INSERT ServicePurchases OFF");
        await transaction.CommitAsync();
        return purchase.Id;
    }

    private async Task RunJobAsync()
    {
        await using var db = _fixture.CreateContext();
        await Payments(db).VerifyPendingPaymentsAsync();
    }

    private async Task CallbackAsync(int orderId)
    {
        await using var db = _fixture.CreateContext();
        await Payments(db).HandleGeideaCallbackAsync(orderId);
    }

    private async Task<(string?, string?)> StateAsync(int orderId)
    {
        await using var db = _fixture.CreateContext();
        var order = await db.OrderHeaders.AsNoTracking().SingleAsync(o => o.Id == orderId);
        return (order.OrderStatus, order.PaymentStatus);
    }

    private async Task<int> StockAsync(int productId)
    {
        await using var db = _fixture.CreateContext();
        return await db.Products.Where(p => p.Id == productId).Select(p => p.StockQuantity).SingleAsync();
    }

    private GeideaSettings Settings => new()
    {
        BaseUrl = _geidea.Url, MerchantPublicKey = "key", MerchantApiPassword = "secret", CallbackUrlOverride = "https://shop.test"
    };

    private OrderGateway Gateway(AppDbContext db) => new(
        db, MsOptions.Create(Settings), MsOptions.Create(new TamaraSettings()), MsOptions.Create(new TappySettings()),
        MsOptions.Create(new AppUrlOptions()), NullLogger<OrderGateway>.Instance);

    private PaymentService Payments(AppDbContext db)
    {
        var settings = Settings;
        settings.MerchantPublicKey = "00000000-0000-0000-0000-000000000000"; // starting a payment checks the format
        return new PaymentService(
            db, NoOp<ICartService>.Create(),
            new InventoryService(db, _clock, NoOp<IAdminNotificationService>.Create(), NoOp<IStockNotificationFulfillmentService>.Create(),
                null!, NullLogger<InventoryService>.Instance),
            new PromoCodeService(db, _clock), _clock,
            MsOptions.Create(settings), MsOptions.Create(new TamaraSettings()), MsOptions.Create(new TappySettings()),
            MsOptions.Create(new AppUrlOptions { PublicApiBaseUrl = "https://api.test", FrontendBaseUrl = "https://shop.test" }),
            MsOptions.Create(new PaymentVerificationOptions()), NoOp<IOrderNotificationService>.Create(), NullLogger<PaymentService>.Instance,
            new OrderAccessTokenService(new Microsoft.AspNetCore.DataProtection.EphemeralDataProtectionProvider()), _alerts);
    }

    private sealed class TestClock : IDateTimeProvider
    {
        public DateTime Now { get; set; } = DateTime.UtcNow;
        public DateTime UtcNow => Now;
    }

    private sealed class AlertRecorder : IAdminNotificationService
    {
        private readonly List<UnconfirmedPayment> _all = [];

        public IReadOnlyList<UnconfirmedPayment> For(int orderId) => _all.Where(p => p.Id == orderId && !p.IsService).ToList();

        public Task NotifyUnconfirmedPaymentsAsync(IReadOnlyList<UnconfirmedPayment> payments, CancellationToken cancellationToken = default)
        {
            _all.AddRange(payments);
            return Task.CompletedTask;
        }

        public Task NotifyNewReturnRequestAsync(int returnRequestId, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task CheckProductStockLevelsAsync(int productId, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task CheckVariantStockLevelsAsync(int variantId, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task NotifyStockShortageAsync(int orderId, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task NotifyStockNotificationRequestAsync(int productId, string customerEmail, string? phoneNumber, int? variantId, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task SendLowStockDigestAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class GeideaStandIn : IDisposable
    {
        private readonly HttpListener _listener = new();
        private readonly ConcurrentDictionary<string, object> _orders = new();

        public GeideaStandIn()
        {
            using var probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            Url = $"http://localhost:{((IPEndPoint)probe.LocalEndpoint).Port}";
            probe.Stop();
            _listener.Prefixes.Add(Url + "/");
            _listener.Start();
            _ = Task.Run(ServeAsync);
        }

        public string Url { get; }
        public (int Status, string Body)? Fail { get; set; }
        public ConcurrentQueue<(string Path, JsonElement Body)> Requests { get; } = new();

        public void Pay(string reference, decimal amount, string id) => Set(reference, "Success", amount, id);
        public void Set(string reference, string status, decimal? amount, string id) =>
            _orders[reference] = new { orderId = id, status, amount };

        private async Task ServeAsync()
        {
            while (_listener.IsListening)
            {
                HttpListenerContext context;
                try { context = await _listener.GetContextAsync(); }
                catch (Exception) { return; }

                using var reader = new StreamReader(context.Request.InputStream);
                var body = await reader.ReadToEndAsync();
                var path = context.Request.Url!.AbsolutePath;
                Requests.Enqueue((path, body.Length == 0 ? default : JsonDocument.Parse(body).RootElement));

                var (status, answer) = Fail ?? (200, JsonSerializer.Serialize(Answer(path, context.Request.QueryString["MerchantReferenceId"])));
                context.Response.StatusCode = status;
                await context.Response.OutputStream.WriteAsync(Encoding.UTF8.GetBytes(answer));
                context.Response.Close();
            }
        }

        private object Answer(string path, string? reference)
        {
            if (path.EndsWith("/direct/order"))
            {
                return _orders.TryGetValue(reference!, out var order)
                    ? new { responseCode = "000", detailedResponseCode = "000", order }
                    : new { responseCode = "100", detailedResponseCode = "100", detailedResponseMessage = "No orders found" };
            }

            return new { responseCode = "000", detailedResponseCode = "000", session = new { id = "session-1" } };
        }

        public void Dispose() => _listener.Close();
    }
}
