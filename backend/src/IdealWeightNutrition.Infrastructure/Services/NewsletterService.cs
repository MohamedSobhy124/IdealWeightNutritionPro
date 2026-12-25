using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Contracts.Newsletter;
using IdealWeightNutrition.Domain.Engagement;
using IdealWeightNutrition.Infrastructure.Persistence;
using IdealWeightNutrition.Infrastructure.Options;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IdealWeightNutrition.Infrastructure.Services;

internal sealed partial class NewsletterService(
    AppDbContext db,
    IDateTimeProvider clock,
    IEmailService email,
    IDataProtectionProvider dataProtection,
    IDistributedCache cache,
    IOptions<AppUrlOptions> urls,
    ILogger<NewsletterService> logger) : INewsletterService
{
    private const string Thanks = "Thank you for subscribing!";
    private const string Unsubscribed = "You have been unsubscribed from our newsletter.";
    private static readonly TimeSpan LinkLifetime = TimeSpan.FromDays(7);

    /// <summary>At most one email per address in this time, so the form cannot be used to flood an inbox.</summary>
    private static readonly TimeSpan LinkPause = TimeSpan.FromMinutes(10);

    private readonly AppDbContext _db = db;
    private readonly IDateTimeProvider _clock = clock;
    private readonly ITimeLimitedDataProtector _links = NewsletterLinks.Protector(dataProtection);

    public async Task<NewsletterSubscribeResponse> SubscribeAsync(
        string email,
        string? source,
        CancellationToken cancellationToken = default)
    {
        var normalized = NormalizeEmail(email);
        if (!IsValidEmail(normalized))
            throw new InvalidOperationException("Please enter a valid email address.");

        var existing = await _db.NewsletterSubscriptions
            .FirstOrDefaultAsync(n => n.Email == normalized, cancellationToken);

        if (existing is not null)
        {
            // The same thank-you as for a new address: the form must not tell who is subscribed.
            if (existing.IsActive)
                return new NewsletterSubscribeResponse { Message = Thanks };

            existing.IsActive = true;
            existing.SubscribedDate = _clock.Now;
            existing.UnsubscribedDate = null;
            existing.Source = source ?? existing.Source;
            await _db.SaveChangesAsync(cancellationToken);

            return new NewsletterSubscribeResponse { Message = Thanks };
        }

        _db.NewsletterSubscriptions.Add(new NewsletterSubscription
        {
            Email = normalized,
            SubscribedDate = _clock.Now,
            IsActive = true,
            Source = source ?? "Storefront"
        });
        await _db.SaveChangesAsync(cancellationToken);

        return new NewsletterSubscribeResponse { Message = Thanks };
    }

    public async Task<NewsletterSubscriptionListResponse> ListSubscriptionsAsync(
        AdminNewsletterQuery request,
        CancellationToken cancellationToken = default)
    {
        var page = Math.Max(1, request.Page);
        var pageSize = Math.Clamp(request.PageSize, 1, 100);
        var query = _db.NewsletterSubscriptions.AsNoTracking();

        if (string.Equals(request.Status, "active", StringComparison.OrdinalIgnoreCase))
            query = query.Where(n => n.IsActive);
        else if (string.Equals(request.Status, "inactive", StringComparison.OrdinalIgnoreCase))
            query = query.Where(n => !n.IsActive);

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim();
            query = query.Where(n => n.Email.Contains(term) || (n.Source != null && n.Source.Contains(term)));
        }

        var total = await query.CountAsync(cancellationToken);
        var descending = ListOrder.Descending(request.Dir);
        var sorted = request.Sort?.ToLowerInvariant() switch
        {
            "email" => query.By(n => n.Email, descending),
            "subscribeddate" => query.By(n => n.SubscribedDate, descending),
            _ => query.OrderByDescending(n => n.SubscribedDate)
        };
        var items = await sorted
            .ThenByDescending(n => n.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(n => new NewsletterSubscriptionDto
            {
                Id = n.Id,
                Email = n.Email,
                SubscribedDate = n.SubscribedDate,
                IsActive = n.IsActive,
                UnsubscribedDate = n.UnsubscribedDate,
                Source = n.Source
            })
            .ToListAsync(cancellationToken);

        return new NewsletterSubscriptionListResponse { Items = items, TotalCount = total, Page = page, PageSize = pageSize };
    }

    public async Task ToggleActiveAsync(int id, CancellationToken cancellationToken = default)
    {
        var subscription = await _db.NewsletterSubscriptions.FirstOrDefaultAsync(n => n.Id == id, cancellationToken)
            ?? throw new InvalidOperationException("Subscription not found.");

        subscription.IsActive = !subscription.IsActive;
        if (subscription.IsActive)
        {
            subscription.UnsubscribedDate = null;
            subscription.SubscribedDate = _clock.Now;
        }
        else
        {
            subscription.UnsubscribedDate = _clock.Now;
        }

        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task DeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        var subscription = await _db.NewsletterSubscriptions.FirstOrDefaultAsync(n => n.Id == id, cancellationToken)
            ?? throw new InvalidOperationException("Subscription not found.");

        _db.NewsletterSubscriptions.Remove(subscription);
        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task<byte[]> ExportActiveCsvAsync(CancellationToken cancellationToken = default)
    {
        var rows = await _db.NewsletterSubscriptions.AsNoTracking()
            .Where(n => n.IsActive)
            .OrderByDescending(n => n.SubscribedDate)
            .Select(n => new { n.Email, n.SubscribedDate, n.Source })
            .ToListAsync(cancellationToken);

        var csv = new StringBuilder();
        csv.AppendLine("Email,Subscribed Date,Source");
        foreach (var row in rows)
        {
            csv.Append(CsvText.Cell(row.Email)).Append(',')
                .Append(CultureInfo.InvariantCulture, $"{row.SubscribedDate:yyyy-MM-dd HH:mm:ss}").Append(',')
                .Append(CsvText.Cell(row.Source ?? "N/A"))
                .AppendLine();
        }

        return Encoding.UTF8.GetBytes(csv.ToString());
    }

    public async Task<NewsletterStatusResponse> GetStatusAsync(
        string email,
        CancellationToken cancellationToken = default)
    {
        var normalized = NormalizeEmail(email);
        var subscription = await _db.NewsletterSubscriptions
            .AsNoTracking()
            .FirstOrDefaultAsync(n => n.Email == normalized, cancellationToken);

        return new NewsletterStatusResponse
        {
            IsSubscribed = subscription is not null && subscription.IsActive
        };
    }

    public async Task<NewsletterUnsubscribeResponse> UnsubscribeAsync(
        string email,
        CancellationToken cancellationToken = default)
    {
        var normalized = NormalizeEmail(email);
        var subscription = await _db.NewsletterSubscriptions
            .FirstOrDefaultAsync(n => n.Email == normalized, cancellationToken)
            ?? throw new InvalidOperationException("Subscription not found.");

        await DeactivateAsync(subscription, cancellationToken);
        return new NewsletterUnsubscribeResponse { Message = Unsubscribed };
    }

    public async Task<NewsletterUnsubscribeResponse> SendUnsubscribeLinkAsync(
        string address,
        CancellationToken cancellationToken = default)
    {
        var normalized = NormalizeEmail(address);
        if (!IsValidEmail(normalized))
            throw new InvalidOperationException("Please enter a valid email address.");

        if (await _db.NewsletterSubscriptions.AsNoTracking()
                .AnyAsync(n => n.Email == normalized && n.IsActive, cancellationToken)
            && await MaySendLinkAsync(normalized, cancellationToken))
        {
            var link = NewsletterLinks.Unsubscribe(_links, urls.Value, normalized, LinkLifetime);
            var body = $"""
                <p>We received a request to stop our newsletter for this email address.</p>
                <p><a href="{link}">Unsubscribe</a></p>
                <p>The link works for 7 days. If this wasn't you, you can ignore this email.</p>
                """;
            try
            {
                await email.SendAsync(normalized, "Unsubscribe from our newsletter — Ideal Weight Nutrition", body, cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // The answer stays the same; a different one would tell that the address is subscribed.
                logger.LogError(ex, "Failed to send the unsubscribe link to {Email}", LogMask.Email(normalized));
                await cache.RemoveAsync(PauseKey(normalized), cancellationToken);
            }
        }

        return new NewsletterUnsubscribeResponse
        {
            Message = "If this email is subscribed, we have sent it a link to unsubscribe.",
            ConfirmationSent = true
        };
    }

    public async Task<NewsletterUnsubscribeResponse> UnsubscribeWithTokenAsync(
        string token,
        CancellationToken cancellationToken = default)
    {
        string address;
        try
        {
            address = _links.Unprotect(token.Trim());
        }
        catch (CryptographicException)
        {
            throw new InvalidOperationException("This link is no longer valid. Enter your email to get a new one.");
        }

        var subscription = await _db.NewsletterSubscriptions
            .FirstOrDefaultAsync(n => n.Email == address, cancellationToken);
        if (subscription is not null)
            await DeactivateAsync(subscription, cancellationToken);

        return new NewsletterUnsubscribeResponse { Message = Unsubscribed };
    }

    private async Task DeactivateAsync(NewsletterSubscription subscription, CancellationToken cancellationToken)
    {
        if (!subscription.IsActive)
            return;

        subscription.IsActive = false;
        subscription.UnsubscribedDate = _clock.Now;
        await _db.SaveChangesAsync(cancellationToken);
    }

    private async Task<bool> MaySendLinkAsync(string address, CancellationToken cancellationToken)
    {
        if (await cache.GetStringAsync(PauseKey(address), cancellationToken) is not null)
            return false;

        await cache.SetStringAsync(
            PauseKey(address),
            "1",
            new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = LinkPause },
            cancellationToken);
        return true;
    }

    private static string PauseKey(string address) =>
        $"newsletter-link:{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(address)))}";

    private static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();

    private static bool IsValidEmail(string email) => EmailRegex().IsMatch(email);

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$", RegexOptions.IgnoreCase)]
    private static partial Regex EmailRegex();
}
