namespace IdealWeightNutrition.Application.Abstractions;

/// <summary>The answers the shop keeps for a few minutes: products, categories, brands, offers, services.</summary>
public interface IShopCache
{
    /// <summary>Drops them all, so the next visitor sees what staff just saved.</summary>
    Task ClearAsync(CancellationToken cancellationToken = default);
}
