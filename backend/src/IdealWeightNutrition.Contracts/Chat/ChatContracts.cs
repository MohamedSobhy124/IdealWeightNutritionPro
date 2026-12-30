namespace IdealWeightNutrition.Contracts.Chat;

public sealed class ChatMessageDto
{
    public required int Id { get; init; }
    public required bool FromStaff { get; init; }
    public string? StaffName { get; init; }
    public required string Text { get; init; }
    public required string ClientId { get; init; }
    /// <summary>UTC.</summary>
    public required DateTime SentAt { get; init; }
}

/// <summary>What the customer's own chat window shows.</summary>
public sealed class CustomerChatDto
{
    /// <summary>A staff member has the admin area open.</summary>
    public required bool StaffOnline { get; init; }
    /// <summary>The server knows the account: no name is asked, and a guest key has done its work.</summary>
    public required bool SignedIn { get; init; }
    public required bool Started { get; init; }
    public required bool IsClosed { get; init; }
    /// <summary>The newest message staff have seen.</summary>
    public required int StaffReadId { get; init; }
    public required int CustomerReadId { get; init; }
    public required IReadOnlyList<ChatMessageDto> Messages { get; init; }
    public required bool HasOlder { get; init; }
}

/// <summary>One chat in the staff inbox.</summary>
public sealed class ChatConversationDto
{
    public required int Id { get; init; }
    public required string CustomerName { get; init; }
    public string? Email { get; init; }
    public string? Phone { get; init; }
    public required bool HasAccount { get; init; }
    public required bool IsClosed { get; init; }
    public string? AnsweredBy { get; init; }
    public required string Language { get; init; }
    public string? Page { get; init; }
    public required bool Online { get; init; }
    public required DateTime LastMessageAt { get; init; }
    public string? LastText { get; init; }
    public required bool LastFromStaff { get; init; }
    public required int Unread { get; init; }
    public required int CustomerReadId { get; init; }
}

public sealed class StaffChatDto
{
    public required ChatConversationDto Conversation { get; init; }
    public required IReadOnlyList<ChatMessageDto> Messages { get; init; }
    public required bool HasOlder { get; init; }
}

public sealed class ChatUnreadDto
{
    /// <summary>Chats with something staff have not read.</summary>
    public required int Count { get; init; }
}

public sealed class ChatListQuery
{
    /// <summary>"open", "unread", "closed", or anything else for all.</summary>
    public string? Filter { get; init; }
    public string? Search { get; init; }
    public int Page { get; init; } = 1;
}

public sealed class StartChatRequest
{
    /// <summary>Guests only; for someone signed in the account is used.</summary>
    public string? Name { get; init; }
    public string? Email { get; init; }
    public string? Phone { get; init; }
    public string? Text { get; init; }
    public string? ClientId { get; init; }
    public string? Language { get; init; }
    public string? Page { get; init; }
}

public sealed class SendChatMessageRequest
{
    public string? Text { get; init; }
    public string? ClientId { get; init; }
    /// <summary>Customers only: the language they read the shop in now.</summary>
    public string? Language { get; init; }
    public string? Page { get; init; }
}

public sealed class ReadChatRequest
{
    /// <summary>The newest message on screen.</summary>
    public int UpToId { get; init; }
}
