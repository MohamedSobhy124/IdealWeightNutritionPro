using IdealWeightNutrition.Contracts.Chat;
using IdealWeightNutrition.Contracts.Common;

namespace IdealWeightNutrition.Application.Abstractions;

/// <summary>Who is writing: an account, a guest's secret key, or both right after a guest signed in.</summary>
public sealed record ChatCustomer(string? UserId, string? GuestKey);

public interface IChatService
{
    Task<CustomerChatDto> GetOwnAsync(ChatCustomer customer, int? beforeId, CancellationToken cancellationToken = default);
    /// <summary>The customer's chat number, or null when they have none.</summary>
    Task<int?> FindOwnIdAsync(ChatCustomer customer, CancellationToken cancellationToken = default);
    Task<ChatMessageDto> StartAsync(ChatCustomer customer, StartChatRequest request, CancellationToken cancellationToken = default);
    /// <summary>Null when the customer has no chat yet.</summary>
    Task<ChatMessageDto?> SendAsync(ChatCustomer customer, SendChatMessageRequest request, CancellationToken cancellationToken = default);
    Task MarkOwnReadAsync(ChatCustomer customer, int upToId, CancellationToken cancellationToken = default);

    Task<PagedResult<ChatConversationDto>> ListAsync(ChatListQuery query, CancellationToken cancellationToken = default);
    Task<int> CountUnreadAsync(CancellationToken cancellationToken = default);
    Task<StaffChatDto?> GetAsync(int conversationId, int? beforeId, CancellationToken cancellationToken = default);
    Task<ChatMessageDto?> ReplyAsync(int conversationId, string staffUserId, SendChatMessageRequest request, CancellationToken cancellationToken = default);
    Task<bool> MarkReadAsync(int conversationId, int upToId, CancellationToken cancellationToken = default);
    Task<bool> SetClosedAsync(int conversationId, bool closed, CancellationToken cancellationToken = default);
    /// <summary>The name customers see: the first name, or null for "the team".</summary>
    Task<string?> StaffNameAsync(string staffUserId, CancellationToken cancellationToken = default);
}

/// <summary>Who has a live connection right now.</summary>
public interface IChatPresence
{
    bool StaffOnline { get; }
    bool CustomerOnline(int conversationId);
    /// <summary>The page the customer has open, when it is known.</summary>
    string? CustomerPage(int conversationId);
}

/// <summary>Tells open chat windows what changed. It never fails: the message is already stored.</summary>
public interface IChatRealtime
{
    Task MessageAsync(ChatConversationDto conversation, ChatMessageDto message);
    Task ReadAsync(int conversationId, bool byStaff, int upToId);
    Task ChangedAsync(ChatConversationDto conversation);
    /// <summary>The chat went into another one (a guest signed in).</summary>
    Task RemovedAsync(int conversationId);
}
