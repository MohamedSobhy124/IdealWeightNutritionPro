namespace IdealWeightNutrition.Domain.Engagement;

/// <summary>One customer's chat with the shop. It stays the same chat when it is closed and opened again.</summary>
public sealed class ChatConversation
{
    public int Id { get; set; }
    /// <summary>The account, for a signed-in customer.</summary>
    public string? UserId { get; set; }
    /// <summary>For a guest: the hash of the secret key only their browser has.</summary>
    public string? GuestKeyHash { get; set; }
    public string CustomerName { get; set; } = string.Empty;
    public string? Email { get; set; }
    public string? Phone { get; set; }
    public bool IsClosed { get; set; }
    /// <summary>Who replied last.</summary>
    public string? AnsweredBy { get; set; }
    /// <summary>"ar" or "en".</summary>
    public string Language { get; set; } = "en";
    /// <summary>The shop page of the last message.</summary>
    public string? Page { get; set; }
    /// <summary>UTC, like all times of the chat.</summary>
    public DateTime CreatedAt { get; set; }
    public DateTime LastMessageAt { get; set; }
    /// <summary>The newest message each side has seen.</summary>
    public int CustomerReadId { get; set; }
    public int StaffReadId { get; set; }
    /// <summary>The newest reply the customer got by email.</summary>
    public int EmailedId { get; set; }
    public List<ChatMessage> Messages { get; set; } = [];
}

public sealed class ChatMessage
{
    public const int MaxLength = 1000;

    public int Id { get; set; }
    public int ConversationId { get; set; }
    public bool FromStaff { get; set; }
    public string? StaffUserId { get; set; }
    public string? StaffName { get; set; }
    public string Text { get; set; } = string.Empty;
    /// <summary>The browser's own number for the message, so sending it again does not store it twice.</summary>
    public string ClientId { get; set; } = string.Empty;
    public DateTime SentAt { get; set; }
}
