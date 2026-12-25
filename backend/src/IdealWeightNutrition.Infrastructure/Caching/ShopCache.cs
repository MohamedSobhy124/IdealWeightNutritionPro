using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Infrastructure.Services;
using Microsoft.AspNetCore.OutputCaching;
using Microsoft.Extensions.Caching.Distributed;

namespace IdealWeightNutrition.Infrastructure.Caching;

public sealed class ShopCache(IDistributedCache lists, IOutputCacheStore answers) : IShopCache
{
    /// <summary>Every kept answer carries this tag (see KeepShopAnswer).</summary>
    public const string Tag = "shop";

    public async Task ClearAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            // The lists first: an answer made in between would keep an old list otherwise.
            await lists.RemoveAsync(CatalogueService.CategoriesCacheKey, cancellationToken);
            await lists.RemoveAsync(CatalogueService.BrandsCacheKey, cancellationToken);
        }
        finally
        {
            // The lists may be on another server (Redis). Prices must not wait for it.
            await answers.EvictByTagAsync(Tag, cancellationToken);
        }
    }
}
