using IdealWeightNutrition.Contracts.Admin;

namespace IdealWeightNutrition.Application.Abstractions;

/// <summary>Emails newsletter subscribers about a flash sale or combo, only when staff ask for it.</summary>
public interface ICampaignAnnouncementService
{
    /// <summary>The last announcement, or null when there was none.</summary>
    Task<AdminAnnouncementDto?> GetFlashSaleAsync(int id, CancellationToken cancellationToken = default);

    Task<AdminAnnouncementDto?> GetComboOfferAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Starts sending in the background. The sale must be live and have products.</summary>
    Task<AdminAnnouncementDto> AnnounceFlashSaleAsync(int id, CancellationToken cancellationToken = default);

    Task<AdminAnnouncementDto> AnnounceComboOfferAsync(int id, CancellationToken cancellationToken = default);
}
