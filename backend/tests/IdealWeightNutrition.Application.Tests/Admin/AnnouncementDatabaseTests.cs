using System.Reflection;
using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Application.Tests.Payments;
using IdealWeightNutrition.Domain.Catalogue;
using IdealWeightNutrition.Domain.Engagement;
using IdealWeightNutrition.Domain.Promotions;
using IdealWeightNutrition.Domain.Time;
using IdealWeightNutrition.Infrastructure.Options;
using IdealWeightNutrition.Infrastructure.Persistence;
using IdealWeightNutrition.Infrastructure.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using MsOptions = Microsoft.Extensions.Options.Options;

namespace IdealWeightNutrition.Application.Tests.Admin;

/// <summary>ADM-18: subscribers hear about an offer only when staff say so, once it can be bought.</summary>
[Trait("Category", "Database")]
public sealed class AnnouncementDatabaseTests(LocalDbFixture fixture) : IClassFixture<LocalDbFixture>
{
    private readonly IDistributedCache _cache = new MemoryDistributedCache(MsOptions.Create(new MemoryDistributedCacheOptions()));
    private readonly IDataProtectionProvider _protection = new EphemeralDataProtectionProvider();
    private readonly IEmailService _email = DispatchProxy.Create<IEmailService, Mailbox>();
    private readonly AnnouncementQueue _queue = new();
    private readonly string _tag = Guid.NewGuid().ToString("N")[..8];

    private Mailbox Mail => (Mailbox)(object)_email;

    [Theory]
    [InlineData(false, 0, true)]
    [InlineData(true, 1, true)]
    [InlineData(true, -3, true)]
    [InlineData(true, 0, false)]
    public async Task An_offer_that_is_off_not_running_or_empty_is_not_announced(bool active, int startsInDays, bool withItem)
    {
        await using var db = fixture.CreateContext();
        var sale = await AddSaleAsync(db, active, startsInDays, withItem);

        await Assert.ThrowsAsync<InvalidOperationException>(() => Service(db).AnnounceFlashSaleAsync(sale.Id));

        Assert.Null(await Service(db).GetFlashSaleAsync(sale.Id));
    }

    [Fact]
    public async Task A_live_sale_is_sent_once_with_a_working_unsubscribe_link_and_counts_failures()
    {
        await using var db = fixture.CreateContext();
        var sale = await AddSaleAsync(db, name: $"<b>{_tag}</b>");
        var (good, bad, gone) = ($"good{_tag}@example.test", $"bad{_tag}@example.test", $"gone{_tag}@example.test");
        db.NewsletterSubscriptions.AddRange(
            new() { Email = good, IsActive = true }, new() { Email = bad, IsActive = true }, new() { Email = gone, IsActive = false });
        await db.SaveChangesAsync();
        Mail.FailsFor = bad;

        Assert.Equal("sending", (await Service(db).AnnounceFlashSaleAsync(sale.Id)).Status);
        await Assert.ThrowsAsync<InvalidOperationException>(() => Service(db).AnnounceFlashSaleAsync(sale.Id));
        Assert.Empty(Mail.Sent);

        await SendNextAsync(db);

        var result = (await Service(db).GetFlashSaleAsync(sale.Id))!;
        Assert.Equal(("sent", 1), (result.Status, result.Failed));
        Assert.Equal(result.Recipients, result.Sent + result.Failed);
        Assert.DoesNotContain(Mail.Sent, m => m.To == gone);
        var body = Assert.Single(Mail.Sent, m => m.To == good).Body;
        Assert.DoesNotContain("<b>", body);
        Assert.Contains("https://store.test/flash-sales", body);

        var token = Uri.UnescapeDataString(body.Split("https://store.test/newsletter/unsubscribe?token=")[1].Split('"')[0]);
        var newsletter = new NewsletterService(
            db, new Clock(), _email, _protection, _cache, MsOptions.Create(new AppUrlOptions()), NullLogger<NewsletterService>.Instance);
        await newsletter.UnsubscribeWithTokenAsync(token);
        Assert.False((await newsletter.GetStatusAsync(good)).IsSubscribed);
        Assert.True((await newsletter.GetStatusAsync(bad)).IsSubscribed);

        // Staff may send it again after it has finished.
        Assert.Equal("sending", (await Service(db).AnnounceFlashSaleAsync(sale.Id)).Status);
    }

    [Fact]
    public async Task An_announcement_cut_short_by_a_restart_says_so()
    {
        await using var db = fixture.CreateContext();
        var sale = await AddSaleAsync(db);
        await Service(db).AnnounceFlashSaleAsync(sale.Id);

        var afterRestart = new CampaignAnnouncementService(db, new Clock(), _cache, new AnnouncementQueue());

        Assert.Equal("stopped", (await afterRestart.GetFlashSaleAsync(sale.Id))!.Status);
        Assert.Equal("sending", (await Service(db).GetFlashSaleAsync(sale.Id))!.Status);
    }

    private async Task SendNextAsync(AppDbContext db)
    {
        await foreach (var next in _queue.ReadAllAsync(CancellationToken.None))
        {
            await new AnnouncementSender(
                db, _email, _cache, _protection, MsOptions.Create(new AppUrlOptions { FrontendBaseUrl = "https://store.test/" }),
                NullLogger<AnnouncementSender>.Instance).SendAsync(next, CancellationToken.None);
            _queue.Close(next.Key);
            return;
        }
    }

    private CampaignAnnouncementService Service(AppDbContext db) => new(db, new Clock(), _cache, _queue);

    private async Task<FlashSale> AddSaleAsync(
        AppDbContext db, bool active = true, int startsInDays = 0, bool withItem = true, string? name = null)
    {
        var category = new Category { Name = "Test", NameAr = "Test", Description = "Test", DescriptionAr = "Test" };
        db.Categories.Add(category);
        await db.SaveChangesAsync();
        var product = new Product
        {
            Title = _tag, TitleAr = "Test", Description = "Test", DescriptionAr = "Test",
            CategryId = category.Id, Price = 50, ListPrice = 50, StockQuantity = 5, CreatedDate = DateTime.UtcNow
        };
        db.Products.Add(product);
        await db.SaveChangesAsync();
        var start = UaeDateTime.Now.AddHours(-1).AddDays(startsInDays);
        var sale = new FlashSale
        {
            Name = name ?? _tag, NameAr = "", Description = "", DescriptionAr = "", ImageUrl = "", IsActive = active,
            StartDate = start, EndDate = start.AddDays(1), CreatedDate = DateTime.UtcNow
        };
        if (withItem)
            sale.Items.Add(new FlashSaleItem
            {
                ProductId = product.Id, FlashSalePrice = 10, FlashSaleQuantity = 1, AddedDate = start, CreatedDate = start
            });
        db.FlashSales.Add(sale);
        await db.SaveChangesAsync();
        return sale;
    }

    public class Mailbox : DispatchProxy
    {
        public List<(string To, string Body)> Sent { get; } = [];
        public string? FailsFor { get; set; }

        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            var to = (string)args![0]!;
            if (to == FailsFor)
                return Task.FromException(new IOException("mail server is away"));
            Sent.Add((to, (string)args[2]!));
            return Task.CompletedTask;
        }
    }

    private sealed class Clock : IDateTimeProvider
    {
        public DateTime Now => UaeDateTime.Now;
        public DateTime UtcNow => DateTime.UtcNow;
    }
}
