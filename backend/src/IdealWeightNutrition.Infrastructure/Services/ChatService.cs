using System.Linq.Expressions;
using System.Security.Cryptography;
using System.Text;
using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Contracts.Chat;
using IdealWeightNutrition.Contracts.Common;
using IdealWeightNutrition.Domain.Engagement;
using IdealWeightNutrition.Infrastructure.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace IdealWeightNutrition.Infrastructure.Services;

internal sealed class ChatService(
    AppDbContext db,
    IChatPresence presence,
    IChatRealtime realtime,
    IDateTimeProvider clock) : IChatService
{
    internal const int MessagesPerPage = 50;
    internal const int ChatsPerPage = 30;

    public async Task<CustomerChatDto> GetOwnAsync(ChatCustomer customer, int? beforeId, CancellationToken cancellationToken = default)
    {
        var id = await FindOwnIdAsync(customer, cancellationToken);
        var chat = id is null
            ? null
            : await db.ChatConversations.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, cancellationToken);
        var (messages, hasOlder) = chat is null ? ([], false) : await MessagesAsync(chat.Id, beforeId, cancellationToken);
        return new CustomerChatDto
        {
            StaffOnline = presence.StaffOnline,
            SignedIn = customer.UserId is not null,
            Started = chat is not null,
            IsClosed = chat?.IsClosed ?? false,
            StaffReadId = chat?.StaffReadId ?? 0,
            CustomerReadId = chat?.CustomerReadId ?? 0,
            Messages = messages,
            HasOlder = hasOlder
        };
    }

    public async Task<int?> FindOwnIdAsync(ChatCustomer customer, CancellationToken cancellationToken = default)
    {
        var guestId = GuestKeyHash(customer.GuestKey) is { } hash
            ? await db.ChatConversations.Where(c => c.GuestKeyHash == hash).Select(c => (int?)c.Id).FirstOrDefaultAsync(cancellationToken)
            : null;
        if (customer.UserId is null)
            return guestId;

        var ownId = await db.ChatConversations.Where(c => c.UserId == customer.UserId).Select(c => (int?)c.Id).FirstOrDefaultAsync(cancellationToken);
        return guestId is null ? ownId : await TakeOverAsync(guestId.Value, ownId, customer.UserId, cancellationToken);
    }

    /// <summary>A guest signed in: the chat now belongs to the account, and the key opens nothing any more.</summary>
    private async Task<int?> TakeOverAsync(int guestId, int? ownId, string userId, CancellationToken cancellationToken)
    {
        if (ownId is null)
        {
            var (name, email, phone) = await AccountAsync(userId, cancellationToken);
            try
            {
                await db.ChatConversations.Where(c => c.Id == guestId).ExecuteUpdateAsync(
                    set => set.SetProperty(c => c.UserId, userId)
                        .SetProperty(c => c.GuestKeyHash, (string?)null)
                        .SetProperty(c => c.CustomerName, name)
                        .SetProperty(c => c.Email, email)
                        .SetProperty(c => c.Phone, c => phone ?? c.Phone),
                    cancellationToken);
                await PublishChangeAsync(guestId);
                return guestId;
            }
            catch (SqlException ex) when (IsDuplicate(ex))
            {
                // Another request of the same customer was first.
                ownId = await db.ChatConversations.Where(c => c.UserId == userId).Select(c => (int?)c.Id).FirstOrDefaultAsync(cancellationToken);
                if (ownId is null || ownId == guestId)
                    return ownId;
            }
        }

        var transaction = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(cancellationToken) : null;
        await using (transaction)
        {
            var guest = await db.ChatConversations.AsNoTracking().FirstOrDefaultAsync(c => c.Id == guestId, cancellationToken);
            if (guest is null)
                return ownId;
            await db.ChatMessages.Where(m => m.ConversationId == guestId)
                .ExecuteUpdateAsync(set => set.SetProperty(m => m.ConversationId, ownId.Value), cancellationToken);
            await db.ChatConversations.Where(c => c.Id == ownId).ExecuteUpdateAsync(
                set => set
                    .SetProperty(c => c.LastMessageAt, c => c.LastMessageAt > guest.LastMessageAt ? c.LastMessageAt : guest.LastMessageAt)
                    .SetProperty(c => c.CustomerReadId, c => c.CustomerReadId > guest.CustomerReadId ? c.CustomerReadId : guest.CustomerReadId)
                    // The lower mark: better to show something as new twice than never.
                    .SetProperty(c => c.StaffReadId, c => c.StaffReadId < guest.StaffReadId ? c.StaffReadId : guest.StaffReadId)
                    .SetProperty(c => c.IsClosed, c => c.IsClosed && guest.IsClosed),
                cancellationToken);
            await db.ChatConversations.Where(c => c.Id == guestId).ExecuteDeleteAsync(cancellationToken);
            if (transaction is not null)
                await transaction.CommitAsync(cancellationToken);
        }

        await realtime.RemovedAsync(guestId);
        await PublishChangeAsync(ownId.Value);
        return ownId;
    }

    public async Task<ChatMessageDto> StartAsync(ChatCustomer customer, StartChatRequest request, CancellationToken cancellationToken = default)
    {
        var text = TextOf(request.Text);
        var id = await FindOwnIdAsync(customer, cancellationToken);
        if (id is null)
        {
            var (name, email, phone) = customer.UserId is null
                ? (Trimmed(request.Name), Trimmed(request.Email), Trimmed(request.Phone))
                : await AccountAsync(customer.UserId, cancellationToken);
            var keyHash = customer.UserId is null ? GuestKeyHash(customer.GuestKey) : null;
            if (customer.UserId is null && keyHash is null)
                throw new InvalidOperationException("The chat could not be opened. Reload the page and try again.");
            if (name is null)
                throw new InvalidOperationException("Name is required.");

            var chat = new ChatConversation
            {
                UserId = customer.UserId,
                GuestKeyHash = keyHash,
                CustomerName = name,
                Email = email,
                Phone = phone,
                Language = request.Language == "ar" ? "ar" : "en",
                Page = ChatPages.PageOf(request.Page),
                CreatedAt = clock.UtcNow,
                LastMessageAt = clock.UtcNow
            };
            db.ChatConversations.Add(chat);
            try
            {
                await db.SaveChangesAsync(cancellationToken);
                id = chat.Id;
            }
            catch (DbUpdateException ex) when (IsDuplicate(ex.InnerException))
            {
                // The same customer started it in another tab at the same moment.
                id = await FindOwnIdAsync(customer, cancellationToken);
            }
            finally
            {
                db.Entry(chat).State = EntityState.Detached;
            }
        }

        return await AddAsync(id!.Value, text, request.ClientId!, request.Page, request.Language, null, null, cancellationToken);
    }

    public async Task<ChatMessageDto?> SendAsync(ChatCustomer customer, SendChatMessageRequest request, CancellationToken cancellationToken = default) =>
        await FindOwnIdAsync(customer, cancellationToken) is { } id
            ? await AddAsync(id, TextOf(request.Text), request.ClientId!, request.Page, request.Language, null, null, cancellationToken)
            : null;

    public async Task<ChatMessageDto?> ReplyAsync(int conversationId, string staffUserId, SendChatMessageRequest request, CancellationToken cancellationToken = default)
    {
        if (!await db.ChatConversations.AnyAsync(c => c.Id == conversationId, cancellationToken))
            return null;
        var name = await StaffNameAsync(staffUserId, cancellationToken);
        return await AddAsync(conversationId, TextOf(request.Text), request.ClientId!, null, null, staffUserId, name, cancellationToken);
    }

    /// <summary>Stores one message, once, and shows it to everyone who has the chat open.</summary>
    private async Task<ChatMessageDto> AddAsync(
        int conversationId, string text, string clientId, string? page, string? language, string? staffUserId, string? staffName,
        CancellationToken cancellationToken)
    {
        var fromStaff = staffUserId is not null;
        var message = new ChatMessage
        {
            ConversationId = conversationId,
            FromStaff = fromStaff,
            StaffUserId = staffUserId,
            StaffName = staffName,
            Text = text,
            ClientId = clientId,
            SentAt = clock.UtcNow
        };
        db.ChatMessages.Add(message);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (IsDuplicate(ex.InnerException))
        {
            return Map(await db.ChatMessages.AsNoTracking()
                .SingleAsync(m => m.ConversationId == conversationId && m.ClientId == clientId, cancellationToken));
        }
        finally
        {
            db.Entry(message).State = EntityState.Detached;
        }

        // Whoever writes has the chat in front of them, so they have read what came before.
        var chats = db.ChatConversations.Where(c => c.Id == conversationId);
        if (fromStaff)
        {
            await chats.ExecuteUpdateAsync(
                set => set.SetProperty(c => c.LastMessageAt, message.SentAt)
                    .SetProperty(c => c.IsClosed, false)
                    .SetProperty(c => c.StaffReadId, c => c.StaffReadId > message.Id ? c.StaffReadId : message.Id)
                    .SetProperty(c => c.AnsweredBy, staffName),
                CancellationToken.None);
        }
        else
        {
            var path = ChatPages.PageOf(page);
            var spoken = language is "ar" or "en" ? language : null;
            await chats.ExecuteUpdateAsync(
                set => set.SetProperty(c => c.LastMessageAt, message.SentAt)
                    .SetProperty(c => c.IsClosed, false)
                    .SetProperty(c => c.CustomerReadId, c => c.CustomerReadId > message.Id ? c.CustomerReadId : message.Id)
                    .SetProperty(c => c.Language, c => spoken ?? c.Language)
                    .SetProperty(c => c.Page, c => path ?? c.Page),
                CancellationToken.None);
        }

        var dto = Map(message);
        if (await SummaryAsync(conversationId) is { } summary)
            await realtime.MessageAsync(summary, dto);
        return dto;
    }

    public async Task MarkOwnReadAsync(ChatCustomer customer, int upToId, CancellationToken cancellationToken = default)
    {
        if (await FindOwnIdAsync(customer, cancellationToken) is not { } id
            || await NewestAsync(id, upToId, cancellationToken) is not { } newest)
            return;
        var changed = await db.ChatConversations.Where(c => c.Id == id && c.CustomerReadId < newest)
            .ExecuteUpdateAsync(set => set.SetProperty(c => c.CustomerReadId, newest), cancellationToken);
        if (changed > 0)
            await realtime.ReadAsync(id, byStaff: false, newest);
    }

    public async Task<bool> MarkReadAsync(int conversationId, int upToId, CancellationToken cancellationToken = default)
    {
        if (await NewestAsync(conversationId, upToId, cancellationToken) is not { } newest)
            return false;
        var changed = await db.ChatConversations.Where(c => c.Id == conversationId && c.StaffReadId < newest)
            .ExecuteUpdateAsync(set => set.SetProperty(c => c.StaffReadId, newest), cancellationToken);
        if (changed > 0)
        {
            await realtime.ReadAsync(conversationId, byStaff: true, newest);
            await PublishChangeAsync(conversationId);
        }

        return true;
    }

    /// <summary>A mark never goes past the messages of this chat, whatever number the browser sends.</summary>
    private Task<int?> NewestAsync(int conversationId, int upToId, CancellationToken cancellationToken) =>
        db.ChatMessages.Where(m => m.ConversationId == conversationId && m.Id <= upToId).MaxAsync(m => (int?)m.Id, cancellationToken);

    public async Task<bool> SetClosedAsync(int conversationId, bool closed, CancellationToken cancellationToken = default)
    {
        var changed = await db.ChatConversations.Where(c => c.Id == conversationId)
            .ExecuteUpdateAsync(set => set.SetProperty(c => c.IsClosed, closed), cancellationToken);
        if (changed == 0)
            return false;
        await PublishChangeAsync(conversationId);
        return true;
    }

    public async Task<PagedResult<ChatConversationDto>> ListAsync(ChatListQuery query, CancellationToken cancellationToken = default)
    {
        var chats = db.ChatConversations.AsNoTracking();
        chats = query.Filter switch
        {
            "open" => chats.Where(c => !c.IsClosed),
            "unread" => chats.Where(HasUnread),
            "closed" => chats.Where(c => c.IsClosed),
            _ => chats
        };
        if (Trimmed(query.Search) is { } search)
        {
            chats = chats.Where(c => c.CustomerName.Contains(search) || c.Email!.Contains(search) || c.Phone!.Contains(search)
                || c.Messages.Any(m => m.Text.Contains(search)));
        }

        var page = Math.Clamp(query.Page, 1, 10_000);
        var total = await chats.CountAsync(cancellationToken);
        var rows = await chats.OrderByDescending(c => c.LastMessageAt).ThenByDescending(c => c.Id)
            .Skip((page - 1) * ChatsPerPage).Take(ChatsPerPage).Select(ToRow).ToListAsync(cancellationToken);
        return new PagedResult<ChatConversationDto>
        {
            Items = rows.ConvertAll(Map), Page = page, PageSize = ChatsPerPage, TotalCount = total
        };
    }

    public Task<int> CountUnreadAsync(CancellationToken cancellationToken = default) =>
        db.ChatConversations.CountAsync(HasUnread, cancellationToken);

    public async Task<StaffChatDto?> GetAsync(int conversationId, int? beforeId, CancellationToken cancellationToken = default)
    {
        if (await SummaryAsync(conversationId) is not { } summary)
            return null;
        var (messages, hasOlder) = await MessagesAsync(conversationId, beforeId, cancellationToken);
        return new StaffChatDto { Conversation = summary, Messages = messages, HasOlder = hasOlder };
    }

    public async Task<string?> StaffNameAsync(string staffUserId, CancellationToken cancellationToken = default)
    {
        var name = await db.Users.Where(u => u.Id == staffUserId).Select(u => u.Name).FirstOrDefaultAsync(cancellationToken);
        var first = Trimmed(name)?.Split(' ', 2)[0];
        // Some accounts have their email address as the name, which is not for customers.
        return first is null || first.Contains('@') ? null : Cut(first, 100);
    }

    private async Task<(IReadOnlyList<ChatMessageDto> Messages, bool HasOlder)> MessagesAsync(
        int conversationId, int? beforeId, CancellationToken cancellationToken)
    {
        var rows = await db.ChatMessages.AsNoTracking()
            .Where(m => m.ConversationId == conversationId && (beforeId == null || m.Id < beforeId))
            .OrderByDescending(m => m.Id).Take(MessagesPerPage + 1).ToListAsync(cancellationToken);
        return (rows.Take(MessagesPerPage).Reverse().Select(Map).ToList(), rows.Count > MessagesPerPage);
    }

    private async Task PublishChangeAsync(int conversationId)
    {
        if (await SummaryAsync(conversationId) is { } summary)
            await realtime.ChangedAsync(summary);
    }

    private async Task<ChatConversationDto?> SummaryAsync(int conversationId) =>
        await db.ChatConversations.AsNoTracking().Where(c => c.Id == conversationId).Select(ToRow).FirstOrDefaultAsync() is { } row
            ? Map(row)
            : null;

    private static readonly Expression<Func<ChatConversation, bool>> HasUnread =
        c => c.Messages.Any(m => !m.FromStaff && m.Id > c.StaffReadId);

    private sealed record Row(ChatConversation Chat, string? LastText, bool LastFromStaff, int Unread);

    private static readonly Expression<Func<ChatConversation, Row>> ToRow = c => new Row(
        c,
        c.Messages.OrderByDescending(m => m.Id).Select(m => m.Text).FirstOrDefault(),
        c.Messages.OrderByDescending(m => m.Id).Select(m => m.FromStaff).FirstOrDefault(),
        c.Messages.Count(m => !m.FromStaff && m.Id > c.StaffReadId));

    private ChatConversationDto Map(Row row) => new()
    {
        Id = row.Chat.Id,
        CustomerName = row.Chat.CustomerName,
        Email = row.Chat.Email,
        Phone = row.Chat.Phone,
        HasAccount = row.Chat.UserId is not null,
        IsClosed = row.Chat.IsClosed,
        AnsweredBy = row.Chat.AnsweredBy,
        Language = row.Chat.Language,
        Page = presence.CustomerPage(row.Chat.Id) ?? row.Chat.Page,
        Online = presence.CustomerOnline(row.Chat.Id),
        LastMessageAt = Utc(row.Chat.LastMessageAt),
        LastText = row.LastText,
        LastFromStaff = row.LastFromStaff,
        Unread = row.Unread,
        CustomerReadId = row.Chat.CustomerReadId
    };

    private static ChatMessageDto Map(ChatMessage message) => new()
    {
        Id = message.Id,
        FromStaff = message.FromStaff,
        StaffName = message.StaffName,
        Text = message.Text,
        ClientId = message.ClientId,
        SentAt = Utc(message.SentAt)
    };

    /// <summary>The database does not say that it is UTC, and browsers would take it for local time.</summary>
    private static DateTime Utc(DateTime value) => DateTime.SpecifyKind(value, DateTimeKind.Utc);

    private async Task<(string? Name, string? Email, string? Phone)> AccountAsync(string userId, CancellationToken cancellationToken)
    {
        var user = await db.Users.AsNoTracking().Where(u => u.Id == userId)
            .Select(u => new { u.Name, u.Email, u.PhoneNumber }).FirstOrDefaultAsync(cancellationToken)
            ?? throw new InvalidOperationException("User not found.");
        return (Cut(Trimmed(user.Name) ?? user.Email ?? userId, 100), user.Email, Cut(Trimmed(user.PhoneNumber), 30));
    }

    /// <summary>The key is random, so a plain hash is enough: there is nothing to guess.</summary>
    internal static string? GuestKeyHash(string? key) =>
        key is { Length: 43 } && key.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_')
            ? Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(key)))
            : null;

    private static string TextOf(string? text) =>
        Trimmed(text) ?? throw new InvalidOperationException("Message is required.");

    private static string? Trimmed(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string? Cut(string? value, int length) => value?.Length > length ? value[..length] : value;

    private static bool IsDuplicate(Exception? exception) => exception is SqlException { Number: 2601 or 2627 };
}
