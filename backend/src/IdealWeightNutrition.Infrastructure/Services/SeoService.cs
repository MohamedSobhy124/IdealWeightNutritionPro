using System.Text;
using System.Xml.Linq;
using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace IdealWeightNutrition.Infrastructure.Services;

/// <summary>
/// Generates sitemap.xml and robots.txt for the storefront.
/// URLs follow the storefront's language strategy: Arabic at the clean URL (x-default) and
/// English at the same URL with <c>?culture=en</c>. Only publicly reachable, indexable pages are
/// listed, and <c>lastmod</c> is emitted only when a real modification date exists.
/// </summary>
internal sealed class SeoService : ISeoService
{
    private static readonly XNamespace SitemapNs = "http://www.sitemaps.org/schemas/sitemap/0.9";
    private static readonly XNamespace XhtmlNs = "http://www.w3.org/1999/xhtml";

    /// <summary>Indexable static storefront paths (track / account / cart etc. are intentionally excluded).</summary>
    internal static readonly string[] StaticPaths =
    {
        "",
        "/shop",
        "/offers",
        "/flash-sales",
        "/combos",
        "/services",
        "/blog",
        "/page/about",
        "/page/help",
        "/page/shipping",
        "/page/return-policy",
        "/page/privacy",
        "/page/terms",
    };

    private readonly AppDbContext _db;
    private readonly IConfiguration _configuration;
    private readonly IDateTimeProvider _clock;
    private readonly ILogger<SeoService> _logger;

    public SeoService(
        AppDbContext db,
        IConfiguration configuration,
        IDateTimeProvider clock,
        ILogger<SeoService> logger)
    {
        _db = db;
        _configuration = configuration;
        _clock = clock;
        _logger = logger;
    }

    public async Task<string> GenerateSitemapXmlAsync(CancellationToken cancellationToken = default)
    {
        var baseUrl = GetBaseUrl();
        var now = _clock.Now;
        var urls = StaticPaths.SelectMany(path => CreateUrls($"{baseUrl}{path}", null)).ToList();

        try
        {
            var products = await _db.Products.AsNoTracking()
                .Where(p => !p.IsDeleted)
                .OrderBy(p => p.Id)
                .Select(p => new { p.SlugEn, p.Id })
                .ToListAsync(cancellationToken);
            // Product has no modification timestamp, so lastmod is omitted rather than guessed.
            urls.AddRange(products.SelectMany(p =>
                CreateUrls($"{baseUrl}/product/{Uri.EscapeDataString(string.IsNullOrWhiteSpace(p.SlugEn) ? p.Id.ToString() : p.SlugEn.Trim())}", null)));

            var categories = await _db.Categories.AsNoTracking()
                .Where(c => !c.IsDeleted)
                .OrderBy(c => c.Id)
                .Select(c => c.Id)
                .ToListAsync(cancellationToken);
            urls.AddRange(categories.SelectMany(id => CreateUrls($"{baseUrl}/shop?categoryId={id}", null)));

            var services = await _db.ServiceSubscriptions.AsNoTracking()
                .Where(s => s.IsActive)
                .OrderBy(s => s.Id)
                .Select(s => new { s.Id, Modified = s.UpdatedDate ?? s.CreatedDate })
                .ToListAsync(cancellationToken);
            urls.AddRange(services.SelectMany(s => CreateUrls($"{baseUrl}/services/{s.Id}", s.Modified)));

            // Same visibility rules as the public flash-sale / combo endpoints (active and in date window).
            var flashSales = await _db.FlashSales.AsNoTracking()
                .Where(f => !f.IsDeleted && f.IsActive && f.StartDate <= now && f.EndDate >= now)
                .OrderBy(f => f.Id)
                .Select(f => new { f.Id, f.StartDate })
                .ToListAsync(cancellationToken);
            urls.AddRange(flashSales.SelectMany(f => CreateUrls($"{baseUrl}/flash-sales/{f.Id}", f.StartDate)));

            var combos = await _db.ComboOffers.AsNoTracking()
                .Where(c => !c.IsDeleted && c.IsActive && c.StartDate <= now && c.EndDate >= now)
                .OrderBy(c => c.Id)
                .Select(c => new { c.Id, c.StartDate })
                .ToListAsync(cancellationToken);
            urls.AddRange(combos.SelectMany(c => CreateUrls($"{baseUrl}/combos/{c.Id}", c.StartDate)));

            var posts = await _db.BlogPosts.AsNoTracking()
                .Where(b => !b.IsDeleted)
                .OrderByDescending(b => b.PublishedDate)
                .Select(b => new { b.Slug, Modified = b.ModifiedDate ?? b.PublishedDate })
                .ToListAsync(cancellationToken);
            urls.AddRange(posts
                .Where(p => !string.IsNullOrWhiteSpace(p.Slug))
                .SelectMany(p => CreateUrls($"{baseUrl}/blog/{Uri.EscapeDataString(p.Slug.Trim())}", p.Modified)));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to load dynamic URLs for sitemap");
        }

        var document = new XDocument(
            new XDeclaration("1.0", "UTF-8", "yes"),
            new XElement(SitemapNs + "urlset",
                new XAttribute(XNamespace.Xmlns + "xhtml", XhtmlNs),
                urls));

        return "<?xml version=\"1.0\" encoding=\"UTF-8\"?>" + Environment.NewLine + document;
    }

    public string GenerateRobotsTxt() => BuildRobotsTxt(GetBaseUrl());

    /// <summary>
    /// robots.txt controls crawling only — private pages are also protected by auth and carry
    /// <c>noindex</c>. Search / sort permutations are kept out of the crawl to save crawl budget.
    /// </summary>
    internal static string BuildRobotsTxt(string baseUrl)
    {
        var builder = new StringBuilder();
        builder.AppendLine("User-agent: AhrefsBot");
        builder.AppendLine("Crawl-delay: 10");
        builder.AppendLine();
        builder.AppendLine("User-agent: SemrushBot");
        builder.AppendLine("Crawl-delay: 10");
        builder.AppendLine();
        builder.AppendLine("User-agent: *");
        builder.AppendLine("Allow: /");
        foreach (var path in new[]
                 {
                     "/admin", "/account", "/auth", "/cart", "/checkout", "/wishlist",
                     "/order/", "/orders/", "/returns/", "/services/confirmation/",
                     "/services/*/checkout", "/newsletter/", "/track", "/api/",
                     "/*?*search=", "/*?*sortBy=",
                 })
        {
            builder.AppendLine($"Disallow: {path}");
        }
        builder.AppendLine();
        builder.AppendLine($"Sitemap: {baseUrl}/sitemap.xml");
        return builder.ToString();
    }

    private string GetBaseUrl() => NormalizeBaseUrl(
        _configuration["SiteSettings:BaseUrl"]
        ?? _configuration["App:FrontendBaseUrl"]
        ?? "https://idealweightnutrition.ae");

    internal static string NormalizeBaseUrl(string configured) =>
        configured.Trim().TrimEnd('/').Replace("http://", "https://", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Two &lt;url&gt; entries per page — Arabic (clean URL, also x-default) and English (<c>?culture=en</c>) —
    /// each carrying the full hreflang set, as Google requires for sitemap-declared alternates.
    /// </summary>
    internal static IEnumerable<XElement> CreateUrls(string url, DateTime? lastModified)
    {
        var english = $"{url}{(url.Contains('?') ? "&" : "?")}culture=en";
        yield return CreateUrl(url, url, english, lastModified);
        yield return CreateUrl(english, url, english, lastModified);
    }

    private static XElement CreateUrl(string loc, string arabic, string english, DateTime? lastModified)
    {
        var element = new XElement(SitemapNs + "url", new XElement(SitemapNs + "loc", loc));
        if (lastModified is { } modified && modified > DateTime.MinValue)
        {
            element.Add(new XElement(SitemapNs + "lastmod", modified.ToString("yyyy-MM-dd")));
        }
        element.Add(Alternate("ar", arabic));
        element.Add(Alternate("en", english));
        element.Add(Alternate("x-default", arabic));
        return element;
    }

    private static XElement Alternate(string hreflang, string href) =>
        new(XhtmlNs + "link",
            new XAttribute("rel", "alternate"),
            new XAttribute("hreflang", hreflang),
            new XAttribute("href", href));
}
