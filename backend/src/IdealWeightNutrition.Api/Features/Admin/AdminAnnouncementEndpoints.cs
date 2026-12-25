using FastEndpoints;
using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Contracts.Admin;
using AuthPolicies = IdealWeightNutrition.Domain.Constants.Policies;

namespace IdealWeightNutrition.Api.Features.Admin;

/// <summary>How the last email to subscribers went. No content when there was none.</summary>
public abstract class GetAnnouncementEndpoint(string route) : EndpointWithoutRequest<AdminAnnouncementDto>
{
    public override void Configure()
    {
        Get($"admin/{route}/{{id}}/announcement");
        Policies(AuthPolicies.Admin);
    }

    protected abstract Task<AdminAnnouncementDto?> GetAsync(int id, CancellationToken ct);

    public override async Task HandleAsync(CancellationToken ct)
    {
        if (await GetAsync(Route<int>("id"), ct) is { } last)
            await Send.OkAsync(last, ct);
        else
            await Send.NoContentAsync(ct);
    }
}

/// <summary>Starts the email to subscribers and answers at once; it is sent in the background.</summary>
public abstract class SendAnnouncementEndpoint(string route) : EndpointWithoutRequest<AdminAnnouncementDto>
{
    public override void Configure()
    {
        Post($"admin/{route}/{{id}}/announcement");
        Policies(AuthPolicies.Admin);
    }

    protected abstract Task<AdminAnnouncementDto> SendAsync(int id, CancellationToken ct);

    public override async Task HandleAsync(CancellationToken ct)
    {
        try
        {
            await Send.OkAsync(await SendAsync(Route<int>("id"), ct), ct);
        }
        catch (InvalidOperationException ex) when (ex.IsForCaller())
        {
            ThrowError(ex.Message, StatusCodes.Status400BadRequest);
        }
    }
}

public sealed class GetFlashSaleAnnouncementEndpoint(ICampaignAnnouncementService announcements)
    : GetAnnouncementEndpoint("flash-sales")
{
    protected override Task<AdminAnnouncementDto?> GetAsync(int id, CancellationToken ct) =>
        announcements.GetFlashSaleAsync(id, ct);
}

public sealed class SendFlashSaleAnnouncementEndpoint(ICampaignAnnouncementService announcements)
    : SendAnnouncementEndpoint("flash-sales")
{
    protected override Task<AdminAnnouncementDto> SendAsync(int id, CancellationToken ct) =>
        announcements.AnnounceFlashSaleAsync(id, ct);
}

public sealed class GetComboOfferAnnouncementEndpoint(ICampaignAnnouncementService announcements)
    : GetAnnouncementEndpoint("combo-offers")
{
    protected override Task<AdminAnnouncementDto?> GetAsync(int id, CancellationToken ct) =>
        announcements.GetComboOfferAsync(id, ct);
}

public sealed class SendComboOfferAnnouncementEndpoint(ICampaignAnnouncementService announcements)
    : SendAnnouncementEndpoint("combo-offers")
{
    protected override Task<AdminAnnouncementDto> SendAsync(int id, CancellationToken ct) =>
        announcements.AnnounceComboOfferAsync(id, ct);
}
