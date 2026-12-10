using IdealWeightNutrition.Contracts.Content;

namespace IdealWeightNutrition.Application.Abstractions;

public interface IStorefrontThemeService
{
    Task<StorefrontThemeDto> GetAsync(CancellationToken cancellationToken = default);

    /// <exception cref="ArgumentException">The theme is not one of <see cref="StorefrontThemes.All"/>.</exception>
    Task<StorefrontThemeDto> SetAsync(string theme, CancellationToken cancellationToken = default);
}
