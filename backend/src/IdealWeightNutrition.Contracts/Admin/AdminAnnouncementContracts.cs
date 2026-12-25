namespace IdealWeightNutrition.Contracts.Admin;

/// <summary>The last email to newsletter subscribers about one flash sale or combo.</summary>
public sealed class AdminAnnouncementDto
{
    /// <summary>"sending", "sent", or "stopped" when the server went down before the end.</summary>
    public required string Status { get; init; }
    public required DateTime StartedAt { get; init; }
    /// <summary>Known once sending has begun.</summary>
    public int? Recipients { get; init; }
    public int Sent { get; init; }
    public int Failed { get; init; }
}
