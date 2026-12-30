using System.Net;
using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Infrastructure.Options;
using IdealWeightNutrition.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace IdealWeightNutrition.Infrastructure.Services;

/// <summary>
/// Emails staff replies to customers who left the shop before they saw them: once, until they come back.
/// </summary>
internal sealed class ChatReplyEmails(
    AppDbContext db,
    IChatPresence presence,
    IEmailService emails,
    IDateTimeProvider clock,
    IOptions<AppUrlOptions> urls)
{
    /// <summary>Staff often write a few messages in a row, and the customer may just be changing pages.</summary>
    internal static readonly TimeSpan Wait = TimeSpan.FromMinutes(2);

    /// <summary>After a long stop of the server, old replies are not sent any more.</summary>
    private static readonly TimeSpan TooOld = TimeSpan.FromDays(1);

    public async Task<int> SendAsync(CancellationToken cancellationToken)
    {
        var now = clock.UtcNow;
        var ready = now - Wait;
        var oldest = now - TooOld;
        var waiting = await db.ChatConversations.AsNoTracking()
            .Where(c => c.Email != null && c.LastMessageAt > oldest && c.LastMessageAt < ready && c.EmailedId <= c.CustomerReadId
                && c.Messages.Any(m => m.FromStaff && m.Id > c.CustomerReadId))
            .Select(c => new
            {
                c.Id, c.Email, c.CustomerName, c.Language, c.EmailedId,
                Replies = c.Messages.Where(m => m.FromStaff && m.Id > c.CustomerReadId).OrderBy(m => m.Id)
                    .Select(m => new { m.Id, m.Text }).ToList()
            })
            .Take(50).ToListAsync(cancellationToken);

        var sent = 0;
        foreach (var chat in waiting.Where(c => !presence.CustomerOnline(c.Id)))
        {
            // Marked first: one email too few is better than the same one every minute.
            var newest = chat.Replies[^1].Id;
            var mine = await db.ChatConversations.Where(c => c.Id == chat.Id && c.EmailedId == chat.EmailedId && c.CustomerReadId < newest)
                .ExecuteUpdateAsync(set => set.SetProperty(c => c.EmailedId, newest), cancellationToken);
            if (mine == 0)
                continue;

            var arabic = chat.Language == "ar";
            var replies = string.Concat(chat.Replies.Select(r =>
                $"""<p dir="auto" style="background:#e3f6ed;border-radius:12px;padding:12px 16px;white-space:pre-wrap">{WebUtility.HtmlEncode(r.Text)}</p>"""));
            var link = $"{urls.Value.FrontendBaseUrl.TrimEnd('/')}/?chat=open";
            var name = WebUtility.HtmlEncode(chat.CustomerName);
            var body = arabic
                ? $"""<div dir="rtl"><p>مرحباً {name}،</p><p>وصلك رد من فريق ايديال ويت للتغذية:</p>{replies}<p><a href="{link}">تابع المحادثة</a> من نفس المتصفح الذي بدأتها منه.</p></div>"""
                : $"""<p>Hello {name},</p><p>The Ideal Weight Nutrition team replied to you:</p>{replies}<p><a href="{link}">Continue the chat</a> in the same browser you started it in.</p>""";
            await emails.SendAsync(chat.Email!, arabic ? "رد على محادثتك" : "A reply to your chat", body, cancellationToken);
            sent++;
        }

        return sent;
    }
}
