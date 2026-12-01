using IdealWeightNutrition.Infrastructure.Options;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Options;

namespace IdealWeightNutrition.Infrastructure.Storage;

/// <summary>
/// Resolves the folder that holds legacy media (Images/, images/, videos/).
/// Order: LegacyStorage:WwwRootPath (if set) → the API's own wwwroot (if it holds media)
/// → the legacy MVC project's wwwroot next to this repo (old local-dev layout).
/// </summary>
internal sealed class LegacyWwwRootPathResolver
{
    public LegacyWwwRootPathResolver(IWebHostEnvironment env, IOptions<LegacyStorageOptions> options)
    {
        if (!string.IsNullOrWhiteSpace(options.Value.WwwRootPath))
        {
            Path = System.IO.Path.GetFullPath(options.Value.WwwRootPath);
            return;
        }

        var apiWebRoot = string.IsNullOrWhiteSpace(env.WebRootPath)
            ? System.IO.Path.Combine(env.ContentRootPath, "wwwroot")
            : env.WebRootPath;

        if (HasMedia(apiWebRoot))
        {
            Path = System.IO.Path.GetFullPath(apiWebRoot);
            return;
        }

        Path = System.IO.Path.GetFullPath(System.IO.Path.Combine(
            env.ContentRootPath,
            "..", "..", "..", "..",
            "IdealWeightNutrition",
            "wwwroot"));
    }

    public string Path { get; }

    public bool Exists => Directory.Exists(Path);

    private static bool HasMedia(string root) =>
        Directory.Exists(System.IO.Path.Combine(root, "Images"))
        || Directory.Exists(System.IO.Path.Combine(root, "images"))
        || Directory.Exists(System.IO.Path.Combine(root, "videos"));
}
