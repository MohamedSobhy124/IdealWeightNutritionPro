namespace IdealWeightNutrition.Contracts.Content;

/// <summary>The seasonal theme the storefront shows (chosen by an admin).</summary>
public sealed class StorefrontThemeDto
{
    /// <summary>One of <see cref="StorefrontThemes.All"/>; "none" means the normal look.</summary>
    public required string Theme { get; init; }
    public DateTime? UpdatedAt { get; init; }
}

public sealed class UpdateStorefrontThemeRequest
{
    public string Theme { get; init; } = StorefrontThemes.None;
}

public static class StorefrontThemes
{
    public const string None = "none";

    public static readonly IReadOnlyList<string> All =
        [None, "ramadan", "eid", "national-day", "summer", "new-year", "white-friday"];
}
