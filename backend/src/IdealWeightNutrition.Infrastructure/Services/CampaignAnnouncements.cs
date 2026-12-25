using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using System.Threading.Channels;
using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Contracts.Admin;
using IdealWeightNutrition.Infrastructure.Options;
using IdealWeightNutrition.Infrastructure.Persistence;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace IdealWeightNutrition.Infrastructure.Services;

/// <param name="Key">One announcement at a time per campaign.</param>
/// <param name="Path">The shop page the email links to.</param>
internal sealed record Announcement(string Key, string Subject, string TextEn, string TextAr, string Path, DateTime StartedAt);

/// <summary>Announcements waiting for <see cref="Hosted.AnnouncementBackgroundService"/>.</summary>
internal sealed class AnnouncementQueue
{
    private readonly Channel<Announcement> _waiting = Channel.CreateUnbounded<Announcement>();
    private readonly ConcurrentDictionary<string, bool> _open = new();

    public bool IsOpen(string key) => _open.ContainsKey(key);

    /// <summary>False when this campaign is already waiting or being sent.</summary>
    public bool TryAdd(Announcement announcement) =>
        _open.TryAdd(announcement.Key, true) && _waiting.Writer.TryWrite(announcement);

    public IAsyncEnumerable<Announcement> ReadAllAsync(CancellationToken cancellationToken) =>
        _waiting.Reader.ReadAllAsync(cancellationToken);

    public void Close(string key) => _open.TryRemove(key, out _);
}

/// <summary>What happened to the last announcement of each campaign. Kept in the cache, so it needs no table.</summary>
internal static class AnnouncementLog
{
    public const string Sending = "sending";
    public const string Sent = "sent";
    public const string Stopped = "stopped";

    private static readonly DistributedCacheEntryOptions Keep = new() { AbsoluteExpirationRelativeToNow = TimeSpan.FromDays(90) };

    public static async Task<AdminAnnouncementDto?> ReadAsync(this IDistributedCache cache, string key, CancellationToken cancellationToken) =>
        await cache.GetStringAsync(Name(key), cancellationToken) is { } json
            ? JsonSerializer.Deserialize<AdminAnnouncementDto>(json)
            : null;

    public static Task WriteAsync(this IDistributedCache cache, string key, AdminAnnouncementDto entry, CancellationToken cancellationToken) =>
        cache.SetStringAsync(Name(key), JsonSerializer.Serialize(entry), Keep, cancellationToken);

    private static string Name(string key) => $"announcement:{key}";
}

internal sealed class CampaignAnnouncementService(
    AppDbContext db,
    IDateTimeProvider clock,
    IDistributedCache cache,
    AnnouncementQueue queue) : ICampaignAnnouncementService
{
    public Task<AdminAnnouncementDto?> GetFlashSaleAsync(int id, CancellationToken cancellationToken = default) =>
        LastAsync(FlashKey(id), cancellationToken);

    public Task<AdminAnnouncementDto?> GetComboOfferAsync(int id, CancellationToken cancellationToken = default) =>
        LastAsync(ComboKey(id), cancellationToken);

    public async Task<AdminAnnouncementDto> AnnounceFlashSaleAsync(int id, CancellationToken cancellationToken = default)
    {
        var sale = await db.FlashSales.AsNoTracking()
            .Where(f => f.Id == id && !f.IsDeleted)
            .Select(f => new
            {
                f.Name, f.NameAr, f.IsActive, f.StartDate, f.EndDate,
                HasItems = f.Items.Any(i => !i.IsDeleted && i.FlashSaleQuantity > 0)
            })
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new InvalidOperationException("Flash sale not found.");

        EnsureLive(sale.IsActive, sale.StartDate, sale.EndDate, sale.HasItems);
        return await StartAsync(new Announcement(
            FlashKey(id),
            $"Flash sale: {sale.Name} | {Arabic(sale.NameAr, sale.Name)}",
            $"Our flash sale \u201c{sale.Name}\u201d is on now.",
            $"بدأ عرض \u201c{Arabic(sale.NameAr, sale.Name)}\u201d الآن.",
            "/flash-sales",
            clock.Now), cancellationToken);
    }

    public async Task<AdminAnnouncementDto> AnnounceComboOfferAsync(int id, CancellationToken cancellationToken = default)
    {
        var combo = await db.ComboOffers.AsNoTracking()
            .Where(c => c.Id == id && !c.IsDeleted)
            .Select(c => new
            {
                c.Name, c.NameAr, c.IsActive, c.StartDate, c.EndDate,
                HasItems = c.Items.Any(i => !i.IsDeleted && i.Quantity > 0)
            })
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new InvalidOperationException("Combo offer not found.");

        EnsureLive(combo.IsActive, combo.StartDate, combo.EndDate, combo.HasItems);
        return await StartAsync(new Announcement(
            ComboKey(id),
            $"Combo offer: {combo.Name} | {Arabic(combo.NameAr, combo.Name)}",
            $"Our combo offer \u201c{combo.Name}\u201d is available now.",
            $"عرض \u201c{Arabic(combo.NameAr, combo.Name)}\u201d متوفر الآن.",
            $"/combos/{id}",
            clock.Now), cancellationToken);
    }

    /// <summary>The email says the offer is on, so it has to be, with something in it to buy.</summary>
    private void EnsureLive(bool isActive, DateTime start, DateTime end, bool hasItems)
    {
        if (CampaignDates.State(isActive, start, end, clock.Now) != CampaignDates.Live)
            throw new InvalidOperationException("Only an offer that is live now can be announced.");
        if (!hasItems)
            throw new InvalidOperationException("Add products before you announce this offer.");
    }

    private async Task<AdminAnnouncementDto> StartAsync(Announcement announcement, CancellationToken cancellationToken)
    {
        if (!queue.TryAdd(announcement))
            throw new InvalidOperationException("This announcement is already being sent.");

        var entry = new AdminAnnouncementDto { Status = AnnouncementLog.Sending, StartedAt = announcement.StartedAt };
        await cache.WriteAsync(announcement.Key, entry, cancellationToken);
        return entry;
    }

    private async Task<AdminAnnouncementDto?> LastAsync(string key, CancellationToken cancellationToken)
    {
        var last = await cache.ReadAsync(key, cancellationToken);
        // Still "sending" while nothing is: the server stopped halfway.
        return last is { Status: AnnouncementLog.Sending } && !queue.IsOpen(key)
            ? new AdminAnnouncementDto
            {
                Status = AnnouncementLog.Stopped,
                StartedAt = last.StartedAt,
                Recipients = last.Recipients,
                Sent = last.Sent,
                Failed = last.Failed
            }
            : last;
    }

    private static string FlashKey(int id) => $"flash-sale:{id}";
    private static string ComboKey(int id) => $"combo-offer:{id}";
    private static string Arabic(string? arabic, string english) => string.IsNullOrWhiteSpace(arabic) ? english : arabic;
}

/// <summary>Sends one announcement to every active subscriber and records how it went.</summary>
internal sealed class AnnouncementSender(
    AppDbContext db,
    IEmailService email,
    IDistributedCache cache,
    IDataProtectionProvider dataProtection,
    IOptions<AppUrlOptions> urls,
    ILogger<AnnouncementSender> logger)
{
    /// <summary>People open old newsletters, so this link lives longer than one that was asked for.</summary>
    private static readonly TimeSpan LinkLifetime = TimeSpan.FromDays(365);
    private const int RecordEvery = 20;

    public async Task SendAsync(Announcement announcement, CancellationToken cancellationToken)
    {
        var links = NewsletterLinks.Protector(dataProtection);
        var addresses = (await db.NewsletterSubscriptions.AsNoTracking()
                .Where(s => s.IsActive)
                .Select(s => s.Email)
                .ToListAsync(cancellationToken))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        int sent = 0, failed = 0;
        Task RecordAsync(string status) => cache.WriteAsync(
            announcement.Key,
            new AdminAnnouncementDto
            {
                Status = status,
                StartedAt = announcement.StartedAt,
                Recipients = addresses.Count,
                Sent = sent,
                Failed = failed
            },
            CancellationToken.None);

        await RecordAsync(AnnouncementLog.Sending);
        try
        {
            foreach (var address in addresses)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var unsubscribe = NewsletterLinks.Unsubscribe(links, urls.Value, address, LinkLifetime);
                try
                {
                    await email.SendAsync(address, announcement.Subject, Body(announcement, unsubscribe), cancellationToken);
                    sent++;
                }
                catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
                {
                    failed++;
                    logger.LogError(ex, "Announcement {Key} was not sent to {Email}", announcement.Key, LogMask.Email(address));
                }

                if ((sent + failed) % RecordEvery == 0)
                    await RecordAsync(AnnouncementLog.Sending);
            }
        }
        catch (OperationCanceledException)
        {
            await RecordAsync(AnnouncementLog.Stopped);
            logger.LogWarning(
                "Announcement {Key} stopped: {Sent} sent, {Failed} failed, {Left} not tried",
                announcement.Key, sent, failed, addresses.Count - sent - failed);
            throw;
        }

        await RecordAsync(AnnouncementLog.Sent);
        logger.LogInformation("Announcement {Key} finished: {Sent} sent, {Failed} failed", announcement.Key, sent, failed);
    }

    private string Body(Announcement announcement, string unsubscribe)
    {
        var page = WebUtility.HtmlEncode(urls.Value.FrontendBaseUrl.TrimEnd('/') + announcement.Path);
        var stop = WebUtility.HtmlEncode(unsubscribe);
        return $"""
            <div dir="rtl" style="text-align:right">
              <p>{WebUtility.HtmlEncode(announcement.TextAr)}</p>
              <p><a href="{page}">شاهد العرض</a></p>
            </div>
            <div dir="ltr" style="text-align:left">
              <p>{WebUtility.HtmlEncode(announcement.TextEn)}</p>
              <p><a href="{page}">See the offer</a></p>
            </div>
            <p style="font-size:12px;color:#666">
              <a href="{stop}">إلغاء الاشتراك</a> · <a href="{stop}">Unsubscribe</a>
            </p>
            """;
    }
}
