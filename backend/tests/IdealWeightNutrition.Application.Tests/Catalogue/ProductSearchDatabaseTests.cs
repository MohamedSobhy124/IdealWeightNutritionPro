using IdealWeightNutrition.Application.Tests.Payments;
using IdealWeightNutrition.Contracts.Catalogue;
using IdealWeightNutrition.Domain.Catalogue;
using IdealWeightNutrition.Infrastructure.Options;
using IdealWeightNutrition.Infrastructure.Persistence;
using IdealWeightNutrition.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using MsOptions = Microsoft.Extensions.Options.Options;

namespace IdealWeightNutrition.Application.Tests.Catalogue;

/// <summary>The product search on a real SQL Server, because the database compares the letters.</summary>
[Trait("Category", "Database")]
public sealed class ProductSearchDatabaseTests(LocalDbFixture fixture) : IClassFixture<LocalDbFixture>, IAsyncLifetime
{
    private const string Whey = "Gold Standard 100% Whey";
    private const string Bar = "Choco Protein Bar";
    private const string Isolate = "Beef Protein Isolate";
    private const string Creatine = "Creatine Micronized 200 Gm";
    private const string Amino = "Amino Fuel";

    public async Task InitializeAsync()
    {
        await using var db = fixture.CreateContext();
        if (await db.Products.AnyAsync()) return;
        var category = new Category { Name = "Test", NameAr = "Test", Description = "Test", DescriptionAr = "Test" };
        var brand = new Brand { Name = "Applied Nutrition", NameAr = "ابلايد نيوترشن", Description = "Test", DescriptionAr = "Test" };
        db.AddRange(category, brand);
        await db.SaveChangesAsync();
        Add(Whey, "جولد ستاندرد 100%واى");
        Add(Bar, "شوكو بروتين بار", trending: true);
        Add(Isolate, "بيف بروتين ايزوليت");
        Add(Creatine, "كرياتين 200 جرام", brand.Id);
        Add(Amino, "امينو فيول بنكهة الفاكهة");
        Add("Deleted Whey", "واى", deleted: true);
        await db.SaveChangesAsync();

        void Add(string title, string titleAr, int? brandId = null, bool trending = false, bool deleted = false) =>
            db.Products.Add(new Product
            {
                Title = title, TitleAr = titleAr, Description = "Test", DescriptionAr = "Test", CategryId = category.Id, BrandId = brandId,
                Price = title == Whey ? 400 : 50, ListPrice = 50, StockQuantity = 10, CreatedDate = DateTime.UtcNow, MinimumStockAlert = 5,
                IsTrending = trending, IsDeleted = deleted, ProductType = ProductType.Simple
            });
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Theory]
    [InlineData("واي", Whey)]
    [InlineData("واى", Whey)]
    [InlineData("WHEY", Whey)]
    [InlineData("أمينو", Amino)]
    [InlineData("بنكهه", Amino)]
    [InlineData("آيزوليت", Isolate)]
    [InlineData("كِرْيَـاتين", Creatine)]
    [InlineData("٢٠٠", Creatine)]
    [InlineData("بار بروتين", Bar)]
    [InlineData("applied creatine", Creatine)]
    [InlineData("كرياتين أبلايد", Creatine)]
    [InlineData("100%", Whey)]
    [InlineData("%", Whey)]
    [InlineData("whey, (gold)", Whey)]
    [InlineData("«واي»، جولد؟", Whey)]
    public async Task Finds_the_product_in_every_usual_spelling_and_word_order(string search, string expected) =>
        Assert.Equal([expected], await SearchAsync(search));

    [Theory]
    [InlineData("omega")]
    [InlineData("omega fish")]
    [InlineData("-")]
    [InlineData("ـ")]
    [InlineData("_")]
    [InlineData("' OR 1=1 --")]
    public async Task Finds_nothing_when_no_word_fits(string search) => Assert.Empty(await SearchAsync(search));

    [Theory]
    [InlineData("whey protein")]
    [InlineData("واي بروتين")]
    public async Task Shows_the_closest_products_when_none_has_every_word(string search)
    {
        // The rarest word leads, even before a trending product.
        Assert.Equal([Whey, Bar, Isolate], await SearchAsync(search, closest: true));
        // An order that the shopper chose still counts.
        Assert.Equal(Whey, (await SearchAsync(search, sortBy: "price_low", closest: true))[^1]);
    }

    [Fact]
    public async Task Close_matches_with_more_words_come_first() =>
        Assert.Equal([Isolate, Bar], await SearchAsync("beef protein omega", closest: true));

    [Fact]
    public async Task Filters_do_not_turn_a_full_match_into_a_close_one() =>
        // The whey costs more than 100; "gold" products must not take its place.
        Assert.Empty(await SearchAsync("whey gold", maxPrice: 100));

    private async Task<List<string>> SearchAsync(string search, string? sortBy = null, decimal? maxPrice = null, bool closest = false)
    {
        await using var db = fixture.CreateContext();
        var cache = new MemoryDistributedCache(MsOptions.Create(new MemoryDistributedCacheOptions()));
        var page = await new CatalogueService(db, cache, MsOptions.Create(new CacheOptions()))
            .ListProductsAsync(new ProductQueryRequest { Search = search, SortBy = sortBy, MaxPrice = maxPrice });
        Assert.Equal(page.Items.Count, page.TotalCount);
        Assert.Equal(closest, page.ClosestMatches);
        return page.Items.Select(p => p.Title).ToList();
    }
}
