using System.Net;
using IdealWeightNutrition.Api.Http;
using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Infrastructure.Caching;
using IdealWeightNutrition.Infrastructure.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.OutputCaching;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IdealWeightNutrition.Application.Tests.Speed;

/// <summary>PRF-05: what staff save shows in the shop at once.</summary>
public sealed class ShopCacheTests : IAsyncLifetime
{
    private readonly HttpClient _client = new();
    private WebApplication _app = null!;
    private int _price = 100;

    public async Task InitializeAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders();
        builder.Services.AddOutputCache();
        builder.Services.AddApiRateLimiting();
        builder.Services.AddDistributedMemoryCache();
        builder.Services.AddScoped<IShopCache, ShopCache>();
        _app = builder.Build();
        _app.UseKeptAnswersThenLimits();
        _app.UseFreshShopAfterAdminSaves();
        _app.MapGet("/api/products", () => _price).KeepShopAnswer(minutes: 5);
        _app.MapGet("/api/admin/products", () => _price);
        _app.MapPut("/api/admin/products/{price:int}", (int price) => _price = price);
        _app.MapPut("/api/admin/refused/{price:int}", (int price) => { _price = price; return Results.BadRequest(); });
        _app.MapPost("/api/cart/{price:int}", (int price) => _price = price);
        await _app.StartAsync();
        _client.BaseAddress = new Uri(_app.Urls.Single());
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _app.DisposeAsync();
    }

    [Fact]
    public async Task A_price_saved_in_the_admin_is_in_the_shop_at_once()
    {
        var lists = _app.Services.GetRequiredService<IDistributedCache>();
        await lists.SetStringAsync(CatalogueService.CategoriesCacheKey, "old");
        await lists.SetStringAsync(CatalogueService.BrandsCacheKey, "old");
        Assert.Equal("100", await ShopAsync("?page=1"));
        Assert.Equal("100", await ShopAsync("?page=2"));

        (await _client.PutAsync("/api/admin/products/80", null)).EnsureSuccessStatusCode();

        Assert.Equal("80", await ShopAsync("?page=1"));
        Assert.Equal("80", await ShopAsync("?page=2"));
        Assert.Null(await lists.GetStringAsync(CatalogueService.CategoriesCacheKey));
        Assert.Null(await lists.GetStringAsync(CatalogueService.BrandsCacheKey));
    }

    [Fact]
    public async Task Reading_a_refused_save_and_a_customer_keep_the_answers()
    {
        Assert.Equal("100", await ShopAsync());

        await _client.GetAsync("/api/admin/products");
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.PutAsync("/api/admin/refused/80", null)).StatusCode);
        await _client.PostAsync("/api/cart/70", null);

        Assert.Equal("100", await ShopAsync());
    }

    [Fact]
    public async Task The_shop_is_fresh_even_when_the_list_store_is_down()
    {
        Assert.Equal("100", await ShopAsync());
        _price = 80;

        var cache = new ShopCache(new StoreThatIsDown(), _app.Services.GetRequiredService<IOutputCacheStore>());
        await Assert.ThrowsAsync<InvalidOperationException>(() => cache.ClearAsync());

        Assert.Equal("80", await ShopAsync());
    }

    [Fact]
    public async Task Kept_answers_do_not_use_up_the_request_limit()
    {
        for (var i = 0; i < 320; i++)
            Assert.Equal("100", await ShopAsync("?page=1"));

        // Still counted: anything the API has to work for.
        var answers = new List<HttpStatusCode>();
        for (var i = 0; i < 320; i++)
            answers.Add((await _client.GetAsync("/api/admin/products")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, answers[0]);
        Assert.Equal(HttpStatusCode.TooManyRequests, answers[^1]);

        // Over the limit, the shop's kept pages keep working.
        Assert.Equal("100", await ShopAsync("?page=1"));
    }

    private Task<string> ShopAsync(string query = "") => _client.GetStringAsync("/api/products" + query);

    private sealed class StoreThatIsDown() : MemoryDistributedCache(Options.Create(new MemoryDistributedCacheOptions())), IDistributedCache
    {
        Task IDistributedCache.RemoveAsync(string key, CancellationToken token) => throw new InvalidOperationException("down");
    }
}
