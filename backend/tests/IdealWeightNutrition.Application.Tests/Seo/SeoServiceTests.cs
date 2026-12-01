using System.Xml.Linq;
using IdealWeightNutrition.Infrastructure.Services;

namespace IdealWeightNutrition.Application.Tests.Seo;

public sealed class SeoServiceTests
{
    private static readonly XNamespace Sm = "http://www.sitemaps.org/schemas/sitemap/0.9";
    private static readonly XNamespace Xhtml = "http://www.w3.org/1999/xhtml";

    [Fact]
    public void CreateUrls_emits_arabic_and_english_entries_with_full_hreflang_set()
    {
        var entries = SeoService.CreateUrls("https://idealweightnutrition.ae/product/whey", null).ToList();

        Assert.Equal(2, entries.Count);
        Assert.Equal("https://idealweightnutrition.ae/product/whey", entries[0].Element(Sm + "loc")!.Value);
        Assert.Equal("https://idealweightnutrition.ae/product/whey?culture=en", entries[1].Element(Sm + "loc")!.Value);

        foreach (var entry in entries)
        {
            var alternates = entry.Elements(Xhtml + "link")
                .ToDictionary(l => l.Attribute("hreflang")!.Value, l => l.Attribute("href")!.Value);
            Assert.Equal("https://idealweightnutrition.ae/product/whey", alternates["ar"]);
            Assert.Equal("https://idealweightnutrition.ae/product/whey?culture=en", alternates["en"]);
            Assert.Equal("https://idealweightnutrition.ae/product/whey", alternates["x-default"]);
        }
    }

    [Fact]
    public void CreateUrls_appends_culture_to_existing_query()
    {
        var english = SeoService.CreateUrls("https://idealweightnutrition.ae/shop?categoryId=3", null).Last();

        Assert.Equal("https://idealweightnutrition.ae/shop?categoryId=3&culture=en", english.Element(Sm + "loc")!.Value);
    }

    [Fact]
    public void CreateUrls_only_writes_lastmod_for_real_dates()
    {
        var withoutDate = SeoService.CreateUrls("https://idealweightnutrition.ae/shop", null).First();
        var withDate = SeoService.CreateUrls("https://idealweightnutrition.ae/blog/x", new DateTime(2026, 3, 4)).First();

        Assert.Null(withoutDate.Element(Sm + "lastmod"));
        Assert.Equal("2026-03-04", withDate.Element(Sm + "lastmod")!.Value);
        Assert.Null(withDate.Element(Sm + "changefreq"));
    }

    [Fact]
    public void Robots_blocks_private_areas_and_points_to_sitemap()
    {
        var robots = SeoService.BuildRobotsTxt("https://idealweightnutrition.ae");

        foreach (var path in new[] { "/admin", "/account", "/auth", "/cart", "/checkout", "/wishlist", "/api/" })
        {
            Assert.Contains($"Disallow: {path}", robots);
        }
        Assert.DoesNotContain("Disallow: /product", robots);
        Assert.DoesNotContain("Disallow: /shop\n", robots);
        Assert.Contains("Sitemap: https://idealweightnutrition.ae/sitemap.xml", robots);
    }

    [Theory]
    [InlineData("http://idealweightnutrition.ae/", "https://idealweightnutrition.ae")]
    [InlineData(" https://idealweightnutrition.ae ", "https://idealweightnutrition.ae")]
    public void NormalizeBaseUrl_forces_https_without_trailing_slash(string configured, string expected)
    {
        Assert.Equal(expected, SeoService.NormalizeBaseUrl(configured));
    }

    [Fact]
    public void Static_paths_exclude_private_and_thin_pages()
    {
        Assert.DoesNotContain("/track", SeoService.StaticPaths);
        Assert.DoesNotContain("/cart", SeoService.StaticPaths);
        Assert.Contains("/shop", SeoService.StaticPaths);
    }
}
