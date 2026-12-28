using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Application.Tests.Payments;
using IdealWeightNutrition.Domain.Catalogue;
using IdealWeightNutrition.Domain.Checkout;
using IdealWeightNutrition.Domain.Constants;
using IdealWeightNutrition.Infrastructure.Services;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace IdealWeightNutrition.Application.Tests.Orders;

/// <summary>
/// PAY-30: backend/sql/2026-12-old-payment-words.sql gives orders of the old site a payment status that
/// the shop knows. Two of them wait until someone has looked them up at Tamara.
/// </summary>
[Trait("Category", "Database")]
public sealed class OldPaymentWordsDatabaseTests : IAsyncLifetime
{
    private const int StockLeft = 8;
    private static readonly DateTime PaidOn = new(2026, 1, 3, 3, 0, 47);

    /// <summary>As they are in the live database.</summary>
    private static OrderHeader[] TheTen =>
    [
        Order(24, PaymentMethods.Tabby, "CLOSED"),
        Order(25, PaymentMethods.Tabby, "CLOSED"),
        Order(34, PaymentMethods.Tabby, "CLOSED"),
        Order(36, PaymentMethods.Tabby, "CLOSED"),
        Order(111, PaymentMethods.Tamara, "fully_refunded", OrderStatuses.Approved),
        Order(116, PaymentMethods.Tamara, "approved"),
        Order(124, PaymentMethods.Tamara, "approved"),
        Order(136, PaymentMethods.Tamara, "authorised"),
        Order(137, PaymentMethods.Tamara, "authorised"),
        Order(164, PaymentMethods.Geidea, "Success")
    ];

    /// <summary>Only "approved" at Tamara, which is not paid.</summary>
    private static readonly int[] NotSure = [116, 124];

    private readonly LocalDbFixture _fixture = new();

    public Task InitializeAsync() => _fixture.InitializeAsync();

    public Task DisposeAsync() => _fixture.DisposeAsync();

    [Theory]
    [InlineData(false)]
    [InlineData(true)] // the lines of the two orders are switched on
    public async Task Paid_orders_can_be_shipped_and_refunded_again(bool tamaraPaidBoth)
    {
        await SaveAsync(TheTen);
        await using var db = _fixture.CreateContext();
        Assert.Empty(await db.ReadyToProcess().ToListAsync());
        var waiting = tamaraPaidBoth ? [] : NotSure;

        var (results, notChanged) = await RunAsync(tamaraPaidBoth);

        Assert.Equal(TheTen.Where(o => !waiting.Contains(o.Id)).Select(o => (o.Id, $"Changed. It was \"{o.PaymentStatus}\".")), results);
        Assert.Equal(waiting, notChanged);
        var after = await db.OrderHeaders.AsNoTracking().OrderBy(o => o.Id).ToListAsync();
        Assert.Equal(
            TheTen.Select(o => (o.Id, o.OrderStatus, NewStatus(o, waiting), o.OrderTotal, PaidOn)),
            after.Select(o => (o.Id, o.OrderStatus, o.PaymentStatus, o.OrderTotal, o.PaymentDate)));

        var paid = after.Where(o => o.PaymentStatus == PaymentStatuses.Paid).ToList();
        Assert.Equal(paid.Select(o => o.Id), await db.ReadyToProcess().Select(o => o.Id).OrderBy(id => id).ToListAsync());
        Assert.All(paid, o => Assert.True(IsAllowed(o, OrderActions.Ship) && IsAllowed(o, OrderActions.Refund)));
        // Someone who paid gets a refund, never just a cancelled order.
        Assert.All(after, o => Assert.Equal(!paid.Contains(o), IsAllowed(o, OrderActions.ForceCancel)));
        // Nothing is sent for the two that wait, and staff can cancel them when Tamara did not pay.
        Assert.All(after.Where(o => waiting.Contains(o.Id)), o =>
            Assert.True(IsAllowed(o, OrderActions.Cancel) && !IsAllowed(o, OrderActions.Ship) && !IsAllowed(o, OrderActions.Refund)));
    }

    [Fact]
    public async Task Every_change_is_in_the_history_once()
    {
        await SaveAsync(TheTen);
        await RunAsync();

        var (results, _) = await RunAsync();

        Assert.All(results, r => Assert.Equal("Nothing to do.", r.Result));
        await using var db = _fixture.CreateContext();
        var history = await db.OrderAuditLogs.AsNoTracking().OrderBy(l => l.OrderHeaderId).ToListAsync();
        Assert.Equal(
            TheTen.Where(o => !NotSure.Contains(o.Id)).Select(o => (o.Id, o.PaymentStatus, NewStatus(o, NotSure))),
            history.Select(l => (l.OrderHeaderId, l.OldPaymentStatus, l.NewPaymentStatus)));
        Assert.All(history, l => Assert.InRange(l.ActionDate, DateTime.UtcNow.AddHours(4).AddMinutes(-5), DateTime.UtcNow.AddHours(4).AddMinutes(5)));

        using var texts = new StreamReader(GetType().Assembly.GetManifestResourceStream("api-messages.ts")!);
        Assert.Contains($"'{history.Select(l => l.Action).Distinct().Single()}':", await texts.ReadToEndAsync());
    }

    [Fact]
    public async Task Without_its_history_nothing_is_changed()
    {
        await SaveAsync(TheTen);
        await using var db = _fixture.CreateContext();
        await db.Database.ExecuteSqlRawAsync(
            "ALTER TABLE OrderAuditLogs ADD CONSTRAINT CK_Refuse CHECK ([Action] <> N'Payment Status Corrected')");

        await Assert.ThrowsAsync<SqlException>(() => RunAsync());

        Assert.Equal(
            TheTen.Select(o => (o.Id, o.PaymentStatus)),
            (await db.OrderHeaders.AsNoTracking().OrderBy(o => o.Id).ToListAsync()).Select(o => (o.Id, o.PaymentStatus)));
    }

    /// <summary>
    /// Why authorised orders become "Paid" and not "Authorized": rechecking an "Authorized" order confirms
    /// it as if it were new. That takes its stock again and sends a confirmation for a year-old order.
    /// </summary>
    [Theory]
    [InlineData(24)]
    [InlineData(136)]
    [InlineData(164)]
    public async Task Rechecking_the_payment_afterwards_does_nothing(int orderId)
    {
        await SaveAsync(TheTen);
        await RunAsync();
        await using var db = _fixture.CreateContext();
        var messages = NoOp<IOrderNotificationService>.Create();
        var payments = TestPayments.Create(db, with => with.AddSingleton(messages)).GetRequiredService<IPaymentService>();

        var answer = await payments.CompleteAsync(orderId, null, null, default);

        Assert.True(answer.IsPaid);
        Assert.Empty(NoOp<IOrderNotificationService>.Calls(messages));
        Assert.Equal(StockLeft, await db.OrderDetails.Where(d => d.OrderHeaderId == orderId)
            .Select(d => db.Products.Single(p => p.Id == d.ProductId).StockQuantity).SingleAsync());
    }

    [Fact]
    public async Task Orders_that_are_not_as_listed_stay_as_they_are()
    {
        var orders = new[]
        {
            Order(24, PaymentMethods.Tabby, PaymentStatuses.Cancelled, OrderStatuses.Cancelled),
            Order(25, PaymentMethods.Geidea, "CLOSED"),
            Order(26, PaymentMethods.Tabby, "CLOSED"),
            Order(34, PaymentMethods.Tabby, "closed"),
            Order(36, PaymentMethods.Tabby, null)
        };
        await SaveAsync(orders);

        var (results, notChanged) = await RunAsync();

        const string leftAlone = "Left alone: its gateway or payment status is not the one in the list.";
        Assert.Equal([(24, leftAlone), (25, leftAlone), (34, leftAlone), (36, leftAlone), (111, "Not found.")], results.Take(5));
        Assert.Equal([25, 26, 34], notChanged);
        await using var db = _fixture.CreateContext();
        Assert.Equal(
            orders.Select(o => (o.Id, o.PaymentStatus)),
            (await db.OrderHeaders.AsNoTracking().OrderBy(o => o.Id).ToListAsync()).Select(o => (o.Id, o.PaymentStatus)));
        Assert.Empty(await db.OrderAuditLogs.ToListAsync());
    }

    [Fact]
    public async Task The_script_knows_every_payment_status_of_the_shop()
    {
        var statuses = typeof(PaymentStatuses).GetFields().Select(f => (string)f.GetRawConstantValue()!).ToList();
        Assert.Contains(PaymentStatuses.PartiallyRefunded, statuses);
        await SaveAsync([.. statuses.Append("").Append("approved").Select((status, i) => Order(1000 + i, PaymentMethods.Tamara, status))]);

        var (_, notChanged) = await RunAsync();

        Assert.Equal([1000 + statuses.Count + 1], notChanged);
    }

    // ---- helpers

    private static OrderHeader Order(int id, string method, string? payment, string status = OrderStatuses.Paid) => new()
    {
        Id = id, Name = "x", PhoneNumber = "0", StreetAddress = "", City = "Dubai", OrderDate = PaidOn, PaymentDate = PaidOn,
        OrderTotal = 100 + id, PaymentMethod = method, PaymentStatus = payment, OrderStatus = status, SessionId = "s", PaymentIntentId = "p"
    };

    private static string? NewStatus(OrderHeader order, int[] waiting) =>
        waiting.Contains(order.Id) ? order.PaymentStatus : order.Id == 111 ? PaymentStatuses.Refunded : PaymentStatuses.Paid;

    private static bool IsAllowed(OrderHeader order, string action) => OrderRules.BlockReason(
        action, new OrderState(order.OrderStatus, order.PaymentStatus, order.PaymentMethod, Refundable: order.OrderTotal)) is null;

    /// <summary>Saves them with their own numbers, each with two units of a product that were taken out of the stock.</summary>
    private async Task SaveAsync(IReadOnlyCollection<OrderHeader> orders)
    {
        await using var db = _fixture.CreateContext();
        var product = new Product
        {
            Title = "Whey", Description = "", StockQuantity = StockLeft, Category = new Category { Name = "c" }, Brand = new Brand { Name = "b" }
        };
        db.Products.Add(product);
        await db.SaveChangesAsync();

        await using var transaction = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlRawAsync("SET IDENTITY_INSERT orderHeaders ON");
        db.OrderHeaders.AddRange(orders);
        await db.SaveChangesAsync();
        await db.Database.ExecuteSqlRawAsync("SET IDENTITY_INSERT orderHeaders OFF");
        db.OrderDetails.AddRange(orders.Select(o => new OrderDetail { OrderHeaderId = o.Id, ProductId = product.Id, Count = 2, Price = 50 }));
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    }

    /// <param name="tamaraPaidBoth">Switches on the lines of 116 and 124, as the script says.</param>
    /// <returns>The two lists the script shows at the end.</returns>
    private async Task<(List<(int Order, string Result)> Results, List<int> NotChanged)> RunAsync(bool tamaraPaidBoth = false)
    {
        using var file = new StreamReader(GetType().Assembly.GetManifestResourceStream("old-payment-words.sql")!);
        var script = await file.ReadToEndAsync();
        Assert.Equal(NotSure.Length, script.Split("-- INSERT").Length - 1);
        if (tamaraPaidBoth)
            script = script.Replace("-- INSERT", "INSERT");

        await using var connection = new SqlConnection(_fixture.ConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(script, connection);
        await using var reader = await command.ExecuteReaderAsync();

        var results = new List<(int, string)>();
        while (await reader.ReadAsync())
            results.Add((reader.GetInt32(reader.GetOrdinal("Order")), reader.GetString(reader.GetOrdinal("Result"))));
        Assert.True(await reader.NextResultAsync());
        var notChanged = new List<int>();
        while (await reader.ReadAsync())
            notChanged.Add(reader.GetInt32(reader.GetOrdinal("Not changed")));
        Assert.False(await reader.NextResultAsync());
        return (results, notChanged);
    }
}
