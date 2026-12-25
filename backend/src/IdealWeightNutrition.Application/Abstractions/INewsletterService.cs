using IdealWeightNutrition.Contracts.Newsletter;

namespace IdealWeightNutrition.Application.Abstractions;

public interface INewsletterService
{
    Task<NewsletterSubscribeResponse> SubscribeAsync(
        string email,
        string? source,
        CancellationToken cancellationToken = default);

    Task<NewsletterSubscriptionListResponse> ListSubscriptionsAsync(
        AdminNewsletterQuery query,
        CancellationToken cancellationToken = default);

    Task ToggleActiveAsync(int id, CancellationToken cancellationToken = default);

    Task DeleteAsync(int id, CancellationToken cancellationToken = default);

    Task<byte[]> ExportActiveCsvAsync(CancellationToken cancellationToken = default);

    Task<NewsletterStatusResponse> GetStatusAsync(
        string email,
        CancellationToken cancellationToken = default);

    /// <summary>For the signed-in owner of the address.</summary>
    Task<NewsletterUnsubscribeResponse> UnsubscribeAsync(
        string email,
        CancellationToken cancellationToken = default);

    /// <summary>For anyone else: emails a link to the address. The answer never says whether it is subscribed.</summary>
    Task<NewsletterUnsubscribeResponse> SendUnsubscribeLinkAsync(
        string email,
        CancellationToken cancellationToken = default);

    Task<NewsletterUnsubscribeResponse> UnsubscribeWithTokenAsync(
        string token,
        CancellationToken cancellationToken = default);
}
