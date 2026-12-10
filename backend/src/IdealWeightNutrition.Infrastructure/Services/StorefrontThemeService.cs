using System.Text.Json;
using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Contracts.Content;
using Microsoft.AspNetCore.Hosting;

namespace IdealWeightNutrition.Infrastructure.Services;

/// <summary>
/// Stores the active seasonal theme in App_Data/storefront-theme.json (outside wwwroot),
/// so switching themes needs no database migration.
/// </summary>
internal sealed class StorefrontThemeService : IStorefrontThemeService
{
    private static readonly SemaphoreSlim Gate = new(1, 1);
    private readonly string _path;

    public StorefrontThemeService(IWebHostEnvironment env) =>
        _path = Path.Combine(env.ContentRootPath, "App_Data", "storefront-theme.json");

    public async Task<StorefrontThemeDto> GetAsync(CancellationToken cancellationToken = default)
    {
        if (!File.Exists(_path))
            return new StorefrontThemeDto { Theme = StorefrontThemes.None };
        try
        {
            await using var stream = File.OpenRead(_path);
            var stored = await JsonSerializer.DeserializeAsync<Stored>(stream, cancellationToken: cancellationToken);
            var theme = stored?.Theme is { } t && StorefrontThemes.All.Contains(t) ? t : StorefrontThemes.None;
            return new StorefrontThemeDto { Theme = theme, UpdatedAt = stored?.UpdatedAt };
        }
        catch (JsonException)
        {
            return new StorefrontThemeDto { Theme = StorefrontThemes.None };
        }
    }

    public async Task<StorefrontThemeDto> SetAsync(string theme, CancellationToken cancellationToken = default)
    {
        var normalized = (theme ?? string.Empty).Trim().ToLowerInvariant();
        if (!StorefrontThemes.All.Contains(normalized))
            throw new ArgumentException($"Unknown theme '{theme}'.", nameof(theme));

        var stored = new Stored(normalized, DateTime.UtcNow);
        await Gate.WaitAsync(cancellationToken);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            await File.WriteAllTextAsync(_path, JsonSerializer.Serialize(stored), cancellationToken);
        }
        finally
        {
            Gate.Release();
        }
        return new StorefrontThemeDto { Theme = stored.Theme, UpdatedAt = stored.UpdatedAt };
    }

    private sealed record Stored(string Theme, DateTime UpdatedAt);
}
