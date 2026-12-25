using FastEndpoints;
using IdealWeightNutrition.Application.Abstractions;
using AuthPolicies = IdealWeightNutrition.Domain.Constants.Policies;

namespace IdealWeightNutrition.Api.Features.Admin;

/// <summary>Brings back a record that "delete" only hid.</summary>
public abstract class RestoreEndpoint(string route) : EndpointWithoutRequest
{
    public override void Configure()
    {
        Post($"admin/{route}/{{id}}/restore");
        Policies(AuthPolicies.Admin);
    }

    protected abstract Task RestoreAsync(int id, CancellationToken ct);

    public override async Task HandleAsync(CancellationToken ct)
    {
        try
        {
            await RestoreAsync(Route<int>("id"), ct);
            await Send.NoContentAsync(ct);
        }
        catch (InvalidOperationException ex) when (ex.IsForCaller())
        {
            ThrowError(ex.Message, StatusCodes.Status404NotFound);
        }
    }
}

public sealed class RestoreAdminCategoryEndpoint(IAdminCatalogueService catalogue) : RestoreEndpoint("categories")
{
    protected override Task RestoreAsync(int id, CancellationToken ct) => catalogue.RestoreCategoryAsync(id, ct);
}

public sealed class RestoreAdminBrandEndpoint(IAdminCatalogueService catalogue) : RestoreEndpoint("brands")
{
    protected override Task RestoreAsync(int id, CancellationToken ct) => catalogue.RestoreBrandAsync(id, ct);
}

public sealed class RestoreAdminFlashSaleEndpoint(IAdminFlashSaleService flashSales) : RestoreEndpoint("flash-sales")
{
    protected override Task RestoreAsync(int id, CancellationToken ct) => flashSales.RestoreAsync(id, ct);
}

public sealed class RestoreAdminComboOfferEndpoint(IAdminComboOfferService combos) : RestoreEndpoint("combo-offers")
{
    protected override Task RestoreAsync(int id, CancellationToken ct) => combos.RestoreAsync(id, ct);
}
