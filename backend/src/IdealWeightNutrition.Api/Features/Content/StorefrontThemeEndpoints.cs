using FastEndpoints;
using IdealWeightNutrition.Api.Http;
using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Contracts.Content;
using AuthPolicies = IdealWeightNutrition.Domain.Constants.Policies;

namespace IdealWeightNutrition.Api.Features.Content;

public sealed class GetStorefrontThemeEndpoint : EndpointWithoutRequest<StorefrontThemeDto>
{
    private readonly IStorefrontThemeService _themes;

    public GetStorefrontThemeEndpoint(IStorefrontThemeService themes) => _themes = themes;

    public override void Configure()
    {
        Get("content/storefront-theme");
        AllowAnonymous();
        Options(x => x.KeepShopAnswer(minutes: 1));
    }

    public override async Task HandleAsync(CancellationToken ct) =>
        await Send.OkAsync(await _themes.GetAsync(ct), ct);
}

public sealed class GetAdminStorefrontThemeEndpoint : EndpointWithoutRequest<StorefrontThemeDto>
{
    private readonly IStorefrontThemeService _themes;

    public GetAdminStorefrontThemeEndpoint(IStorefrontThemeService themes) => _themes = themes;

    public override void Configure()
    {
        Get("admin/storefront-theme");
        Policies(AuthPolicies.Admin);
    }

    public override async Task HandleAsync(CancellationToken ct) =>
        await Send.OkAsync(await _themes.GetAsync(ct), ct);
}

public sealed class UpdateAdminStorefrontThemeEndpoint : Endpoint<UpdateStorefrontThemeRequest, StorefrontThemeDto>
{
    private readonly IStorefrontThemeService _themes;

    public UpdateAdminStorefrontThemeEndpoint(IStorefrontThemeService themes) => _themes = themes;

    public override void Configure()
    {
        Put("admin/storefront-theme");
        Policies(AuthPolicies.Admin);
    }

    public override async Task HandleAsync(UpdateStorefrontThemeRequest req, CancellationToken ct)
    {
        try
        {
            await Send.OkAsync(await _themes.SetAsync(req.Theme, ct), ct);
        }
        catch (ArgumentException)
        {
            ThrowError("Unknown theme.", StatusCodes.Status400BadRequest);
        }
    }
}
