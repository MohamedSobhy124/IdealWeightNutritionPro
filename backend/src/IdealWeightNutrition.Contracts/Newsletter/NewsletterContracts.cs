namespace IdealWeightNutrition.Contracts.Newsletter;

public sealed class NewsletterSubscribeRequest
{
    public string? Email { get; init; }
    public string? Source { get; init; }
}

public sealed class NewsletterSubscribeResponse
{
    public required string Message { get; init; }
}

public sealed class NewsletterStatusResponse
{
    public required bool IsSubscribed { get; init; }
}

public sealed class NewsletterUnsubscribeResponse
{
    public required string Message { get; init; }

    /// <summary>True when nothing changed yet: the address first has to open the link sent to it.</summary>
    public bool ConfirmationSent { get; init; }
}

public sealed class NewsletterUnsubscribeRequest
{
    public string? Email { get; init; }

    /// <summary>From the link in the email. It names the address, so no email is needed with it.</summary>
    public string? Token { get; init; }
}

public sealed class NewsletterSubscriptionDto
{
    public required int Id { get; init; }
    public required string Email { get; init; }
    public required DateTime SubscribedDate { get; init; }
    public required bool IsActive { get; init; }
    public DateTime? UnsubscribedDate { get; init; }
    public string? Source { get; init; }
}
