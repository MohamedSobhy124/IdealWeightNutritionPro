using System.Text;
using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Application.Tests.Payments;
using IdealWeightNutrition.Contracts.Admin;
using IdealWeightNutrition.Domain.Catalogue;
using IdealWeightNutrition.Domain.Checkout;
using IdealWeightNutrition.Domain.Engagement;
using IdealWeightNutrition.Domain.Services;
using IdealWeightNutrition.Infrastructure.Options;
using IdealWeightNutrition.Infrastructure.Persistence;
using IdealWeightNutrition.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using MsOptions = Microsoft.Extensions.Options.Options;

namespace IdealWeightNutrition.Application.Tests.Speed;

/// <summary>PRF-06, PRF-07 and PRF-08: counts, emails, exports and generated variants.</summary>
[Trait("Category", "Database")]
public sealed class HeavyQueriesDatabaseTests(LocalDbFixture fixture) : IClassFixture<LocalDbFixture>
{
    private readonly string _tag = Guid.NewGuid().ToString("N")[..8];

    [Fact]
    public async Task Old_requests_for_sold_out_products_do_not_hold_up_newer_ones()
    {
        await using var db = fixture.CreateContext();
        var soldOut = await ProductAsync(db, stock: 0);
        var back = await ProductAsync(db, stock: 5);
        for (var i = 0; i < 205; i++)
            db.StockNotifications.Add(Request(soldOut, $"old{i}", daysAgo: 30));
        db.StockNotifications.Add(Request(back, "new", daysAgo: 1));
        await db.SaveChangesAsync();
        var mail = new Mail();

        await Alerts(db, mail).ProcessPendingAsync();

        Assert.Equal([$"new-{_tag}@example.test"], mail.Sent.Where(to => to.Contains(_tag)));
    }

    [Fact]
    public async Task An_alert_follows_the_stock_of_the_size_that_was_asked_for()
    {
        await using var db = fixture.CreateContext();
        var product = await ProductAsync(db, stock: 9, ProductType.Variable);
        var empty = new ProductVariant { ProductId = product.Id, Price = 10, StockQuantity = 0 };
        var full = new ProductVariant { ProductId = product.Id, Price = 10, StockQuantity = 2 };
        db.AddRange(empty, full);
        // The number on a product with sizes means nothing; only its sizes can be bought.
        var noSizes = await ProductAsync(db, stock: 9, ProductType.Variable);
        await db.SaveChangesAsync();
        db.AddRange(
            Request(product, "empty", 1, empty.Id), Request(product, "full", 1, full.Id),
            Request(product, "any", 1), Request(noSizes, "none", 1));
        await db.SaveChangesAsync();
        var mail = new Mail();

        await Alerts(db, mail).ProcessPendingAsync();

        Assert.Equal([$"any-{_tag}@example.test", $"full-{_tag}@example.test"], mail.Sent.Where(to => to.Contains(_tag)).Order());
    }

    [Fact]
    public async Task An_email_that_went_out_is_never_sent_again_after_a_stop_in_the_middle()
    {
        await using var db = fixture.CreateContext();
        var product = await ProductAsync(db, stock: 5);
        db.AddRange(Request(product, "a", 3), Request(product, "b", 2), Request(product, "c", 1));
        await db.SaveChangesAsync();
        using var stop = new CancellationTokenSource();
        var mail = new Mail { After = count => { if (count == 1) stop.Cancel(); } };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => Alerts(db, mail).ProcessProductRestockedAsync(product.Id, null, stop.Token));
        await using var restarted = fixture.CreateContext();
        await Alerts(restarted, mail).ProcessProductRestockedAsync(product.Id);

        Assert.Equal(["a", "b", "c"], mail.Sent.Select(to => to[..1]));
    }

    [Fact]
    public async Task One_bad_address_does_not_stop_the_others()
    {
        await using var db = fixture.CreateContext();
        var product = await ProductAsync(db, stock: 5);
        db.AddRange(Request(product, "bad", 2), Request(product, "good", 1));
        await db.SaveChangesAsync();

        var sent = await Alerts(db, new Mail()).ProcessProductRestockedAsync(product.Id);

        Assert.Equal(1, sent);
        Assert.Equal(["bad"], await db.StockNotifications.AsNoTracking()
            .Where(s => s.ProductId == product.Id && !s.IsNotified).Select(s => s.Email.Substring(0, 3)).ToListAsync());
    }

    [Fact]
    public async Task Service_purchase_numbers_are_counted_by_status()
    {
        await using var db = fixture.CreateContext();
        var service = new ServiceSubscription { Title = _tag, TitleAr = _tag, Description = "", DescriptionAr = "", IsActive = true };
        db.Add(service);
        await db.SaveChangesAsync();
        var purchases = new AdminServicePurchaseService(db, NoOp<IPromoCodeService>.Create());
        var before = await purchases.GetStatisticsAsync();
        foreach (var status in new[] { "Pending", "pending", "Approved", "Rejected", "Refunded" })
            db.Add(new ServicePurchase
            {
                ServiceSubscriptionId = service.Id, GuestEmail = $"{_tag}@example.test", GuestName = "Test",
                TotalAmount = 100, PaymentStatus = status, PurchaseDate = DateTime.UtcNow
            });
        await db.SaveChangesAsync();

        var after = await purchases.GetStatisticsAsync();

        Assert.Equal((5, 2, 1, 1), (after.All - before.All, after.Pending - before.Pending,
            after.Approved - before.Approved, after.Rejected - before.Rejected));
    }

    [Fact]
    public async Task The_product_file_has_the_same_columns_and_order()
    {
        await using var db = fixture.CreateContext();
        var first = await ProductAsync(db, stock: 3);
        var second = await ProductAsync(db, stock: 4);
        first.StoreCost = 60;
        await db.SaveChangesAsync();

        var rows = Lines(await Products(db).ExportProductsCsvAsync("all", _tag));

        Assert.StartsWith("Product ID,Title (EN),Title (AR),Category,Price", rows[0]);
        Assert.StartsWith($"{second.Id},", rows[1]);
        Assert.StartsWith($"{first.Id},\"{first.Title}\",\"{first.TitleAr}\",\"{_tag}\",100.00,120.00,60.00,40.00,40.00,3,No,No,No,", rows[2]);
        Assert.Equal(3, rows.Length);
    }

    [Theory]
    [InlineData(20, 10, 200)]
    [InlineData(67, 3, null)]
    public async Task Generating_variants_stops_before_it_makes_hundreds(int sizes, int flavours, int? expected)
    {
        await using var db = fixture.CreateContext();
        var product = await ProductAsync(db, stock: 1);
        foreach (var (name, count) in new[] { ("Size", sizes), ("Flavour", flavours) })
            db.Add(new ProductOption
            {
                ProductId = product.Id, Name = name, NameAr = name,
                OptionValues = Enumerable.Range(1, count).Select(i => new ProductOptionValue { Value = $"{i}", ValueAr = $"{i}" }).ToList()
            });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        var variants = new AdminProductVariantService(db, new Clock(), NoOp<IStockNotificationFulfillmentService>.Create(), null!);

        if (expected is null)
        {
            var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => variants.GenerateVariantsAsync(product.Id));
            Assert.Equal("These options make 201 variants. The limit is 200. Remove some values first.", refused.Message);
        }
        else
        {
            Assert.Equal(expected, (await variants.GenerateVariantsAsync(product.Id)).Created);
            // Running it again adds nothing.
            Assert.Equal(0, (await variants.GenerateVariantsAsync(product.Id)).Created);
        }

        var made = await db.Set<ProductVariant>().Where(v => v.ProductId == product.Id)
            .Select(v => v.VariantOptionValues.Count).ToListAsync();
        Assert.Equal(expected ?? 0, made.Count);
        Assert.All(made, values => Assert.Equal(2, values));
    }

    private async Task<Product> ProductAsync(AppDbContext db, int stock, ProductType type = ProductType.Simple)
    {
        var product = new Product
        {
            Title = $"P {_tag}", TitleAr = $"م {_tag}", Description = "", DescriptionAr = "", Price = 100, ListPrice = 120,
            StockQuantity = stock, ProductType = type, CreatedDate = DateTime.UtcNow,
            Category = new Category { Name = _tag, NameAr = _tag }
        };
        db.Add(product);
        await db.SaveChangesAsync();
        return product;
    }

    private StockNotification Request(Product product, string name, int daysAgo, int? variant = null) => new()
    {
        ProductId = product.Id, ProductVariantId = variant, Email = $"{name}-{_tag}@example.test",
        IsActive = true, CreatedDate = DateTime.UtcNow.AddDays(-daysAgo)
    };

    private static string[] Lines(byte[] file) =>
        Encoding.UTF8.GetString(file).TrimStart('\uFEFF').Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static StockNotificationFulfillmentService Alerts(AppDbContext db, IEmailService mail) => new(
        db, mail, new Clock(), MsOptions.Create(new AppUrlOptions { FrontendBaseUrl = "https://store.test" }),
        NullLogger<StockNotificationFulfillmentService>.Instance);

    private static AdminProductService Products(AppDbContext db) =>
        new(db, null!, NoOp<IAdminProductVariantService>.Create(), NoOp<IStockNotificationFulfillmentService>.Create());

    private sealed class Mail : IEmailService
    {
        public List<string> Sent { get; } = [];
        public Action<int>? After { get; init; }

        public Task SendAsync(string to, string subject, string htmlBody, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (to.StartsWith("bad"))
                throw new InvalidOperationException("Mailbox does not exist.");
            Sent.Add(to);
            After?.Invoke(Sent.Count);
            return Task.CompletedTask;
        }

        public Task SendWithAttachmentAsync(string to, string subject, string htmlBody, byte[] attachment,
            string attachmentFileName, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private sealed class Clock : IDateTimeProvider
    {
        public DateTime Now => DateTime.UtcNow;
        public DateTime UtcNow => DateTime.UtcNow;
    }
}
