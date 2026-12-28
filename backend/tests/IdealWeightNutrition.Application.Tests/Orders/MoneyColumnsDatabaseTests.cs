using IdealWeightNutrition.Application.Tests.Payments;
using IdealWeightNutrition.Domain.Catalogue;
using IdealWeightNutrition.Domain.Checkout;
using IdealWeightNutrition.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace IdealWeightNutrition.Application.Tests.Orders;

/// <summary>
/// PAY-23: this version works on the older float columns, and backend/sql/2026-12-money-columns.sql
/// turns them into decimal ones without changing an amount.
/// </summary>
[Trait("Category", "Database")]
public sealed class MoneyColumnsDatabaseTests : IAsyncLifetime
{
    private const string Switch = "DECLARE @OnlyTheNewApiUsesThisDatabase bit = 0;";
    private readonly LocalDbFixture _fixture = new();
    private int _order;

    public async Task InitializeAsync()
    {
        await _fixture.InitializeAsync();
        await using var db = _fixture.CreateContext();
        await LocalDbFixture.UseFloatMoneyAsync(db);
        await db.Database.ExecuteSqlRawAsync("""
            ALTER TABLE Products ADD CONSTRAINT DF_Products_Free DEFAULT ((0.0000000000000000e+000)) FOR FreeDeliveryMinimumAmount;
            CREATE INDEX IX_Test_Price ON Products (IsDeleted, Price DESC) INCLUDE (ListPrice, StockQuantity) WHERE IsDeleted = 0 WITH (FILLFACTOR = 90);
            CREATE INDEX IX_Test_Other ON Products (StockQuantity);
            """);

        db.Products.Add(new Product
        {
            Title = "Whey", Description = "", Price = 99.99m, ListPrice = 120.5m,
            Category = new Category { Name = "c" }, Brand = new Brand { Name = "b" }
        });
        var order = new OrderHeader { Name = "x", PhoneNumber = "0", StreetAddress = "", City = "Dubai", OrderTotal = 1 };
        db.OrderHeaders.Add(order);
        await db.SaveChangesAsync();
        _order = order.Id;
        // What adding up doubles left behind in older orders: 0.30000000000000004.
        await db.Database.ExecuteSqlRawAsync("UPDATE orderHeaders SET OrderSubtotal = CAST(0.1 AS float) + CAST(0.2 AS float), OrderTotal = 10.005");
    }

    public Task DisposeAsync() => _fixture.DisposeAsync();

    [Fact]
    public async Task Float_columns_are_read_as_exact_amounts()
    {
        await using var db = _fixture.CreateContext();
        Assert.Equal("float", await TypeAsync(db, "orderHeaders", "OrderTotal"));

        var order = await db.OrderHeaders.SingleAsync();
        Assert.Equal((0.30m, 10.01m, null), (order.OrderSubtotal, order.OrderTotal, order.DiscountAmount));
        Assert.Equal(10.01m, await db.OrderHeaders.SumAsync(o => o.OrderTotal));
        Assert.Equal(199.98m, await db.Products.Select(p => p.IsNew ? 0 : p.Price * 2).SingleAsync());
        Assert.Equal(1, await db.Products.CountAsync(p => p.Price >= 99.99m && p.Price <= 99.99m));

        order.DiscountAmount = 0.1m + 0.2m;
        await db.SaveChangesAsync();
        Assert.Equal(1, await db.OrderHeaders.CountAsync(o => o.DiscountAmount == 0.3m));
    }

    [Fact]
    public async Task The_script_does_nothing_until_the_switch_is_set()
    {
        var error = await Assert.ThrowsAsync<SqlException>(() => RunAsync(Script));
        Assert.StartsWith("Nothing was changed.", error.Message);
        await using var db = _fixture.CreateContext();
        Assert.Equal("float", await TypeAsync(db, "Products", "Price"));
    }

    [Fact]
    public async Task The_script_changes_the_type_and_keeps_everything_else()
    {
        await using var db = _fixture.CreateContext();
        var before = await IndexesAsync(db);

        await RunAsync(Script.Replace(Switch, Switch.Replace("= 0", "= 1")));

        foreach (var (table, column) in new[] { ("Products", "Price"), ("Products", "ListPrice"), ("orderHeaders", "OrderTotal"), ("orderDetails", "Price"), ("Cities", "DeliveryCharge") })
            Assert.Equal("decimal", await TypeAsync(db, table, column));
        Assert.Equal(before, await IndexesAsync(db));
        Assert.Equal(2, before.Count(i => i.StartsWith("IX_Test_")));

        var order = await db.OrderHeaders.SingleAsync(o => o.Id == _order);
        Assert.Equal((0.30m, 10.01m, null), (order.OrderSubtotal, order.OrderTotal, order.DiscountAmount));
        var product = await db.Products.SingleAsync();
        Assert.Equal((99.99m, 120.50m, 0m), (product.Price, product.ListPrice, product.FreeDeliveryMinimumAmount));
        Assert.Equal("DF_Products_Free Products.FreeDeliveryMinimumAmount", await db.Database.SqlQuery<string>($"""
            SELECT CONCAT(d.name, ' ', OBJECT_NAME(d.parent_object_id), '.', c.name) AS [Value]
            FROM sys.default_constraints d JOIN sys.columns c ON c.object_id = d.parent_object_id AND c.column_id = d.parent_column_id
            WHERE d.name = 'DF_Products_Free'
            """).SingleAsync());

        // Running it again changes nothing.
        await RunAsync(Script.Replace(Switch, Switch.Replace("= 0", "= 1")));
        Assert.Equal(before, await IndexesAsync(db));
    }

    [Fact]
    public async Task The_script_stops_before_it_touches_something_it_does_not_know()
    {
        await using var db = _fixture.CreateContext();
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE orderDetails ADD CONSTRAINT CK_Price CHECK (Price >= 0)");

        var error = await Assert.ThrowsAsync<SqlException>(() => RunAsync(Script.Replace(Switch, Switch.Replace("= 0", "= 1"))));

        Assert.Contains("CK_Price", error.Message);
        Assert.Equal("float", await TypeAsync(db, "Products", "Price"));
    }

    private static string Script { get; } = ReadScript();

    private static string ReadScript()
    {
        using var reader = new StreamReader(typeof(MoneyColumnsDatabaseTests).Assembly.GetManifestResourceStream("money-columns.sql")!);
        var script = reader.ReadToEnd();
        Assert.Contains(Switch, script);
        return script;
    }

    private async Task RunAsync(string sql)
    {
        await using var connection = new SqlConnection(_fixture.ConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private static Task<string> TypeAsync(AppDbContext db, string table, string column) =>
        db.Database.SqlQuery<string>(
            $"SELECT TYPE_NAME(system_type_id) AS [Value] FROM sys.columns WHERE object_id = OBJECT_ID({table}) AND name = {column}").SingleAsync();

    /// <summary>Every index with its columns, order, filter and fill factor.</summary>
    private static async Task<List<string>> IndexesAsync(AppDbContext db) =>
        await db.Database.SqlQuery<string>($"""
            SELECT CONCAT(i.name, ' ', i.is_unique, ' ', i.fill_factor, ' ', i.filter_definition, ' ',
                (SELECT STRING_AGG(CONCAT(c.name, ':', ic.key_ordinal, ':', ic.is_descending_key, ':', ic.is_included_column), ',') WITHIN GROUP (ORDER BY ic.index_column_id)
                 FROM sys.index_columns ic JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
                 WHERE ic.object_id = i.object_id AND ic.index_id = i.index_id)) AS [Value]
            FROM sys.indexes i JOIN sys.tables t ON t.object_id = i.object_id WHERE i.name IS NOT NULL ORDER BY t.name, i.name
            """).ToListAsync();
}
