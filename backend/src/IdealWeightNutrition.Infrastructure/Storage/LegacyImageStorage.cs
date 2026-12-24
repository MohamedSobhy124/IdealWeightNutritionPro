namespace IdealWeightNutrition.Infrastructure.Storage;

public enum LegacyMediaFolder
{
    FlashSales,
    ComboOffers,
    Blogs,
    Services,
    Categories,
    Brands
}

internal sealed class LegacyImageStorage
{
    private static readonly HashSet<string> AllowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".webp", ".gif"
    };

    private const long MaxUploadBytes = 5 * 1024 * 1024;

    private static readonly Dictionary<LegacyMediaFolder, (string SubFolder, string UrlPrefix)> Folders = new()
    {
        [LegacyMediaFolder.FlashSales] = ("images\\flashsales", @"\images\flashsales\"),
        [LegacyMediaFolder.ComboOffers] = ("images\\combooffers", @"\images\combooffers\"),
        [LegacyMediaFolder.Blogs] = ("images\\blogs", "/images/blogs/"),
        [LegacyMediaFolder.Services] = ("images\\services", @"\images\services\"),
        [LegacyMediaFolder.Categories] = ("images\\categories", @"\images\categories\"),
        [LegacyMediaFolder.Brands] = ("images\\brands", @"\images\brands\"),
    };

    private readonly LegacyWwwRootPathResolver _wwwRoot;

    public LegacyImageStorage(LegacyWwwRootPathResolver wwwRoot) => _wwwRoot = wwwRoot;

    public async Task<string> SaveAsync(
        LegacyMediaFolder folder,
        Stream fileStream,
        string fileName,
        CancellationToken cancellationToken = default)
    {
        var extension = Path.GetExtension(fileName);
        if (string.IsNullOrEmpty(extension) || !AllowedExtensions.Contains(extension))
            throw new InvalidOperationException("Unsupported image type. Use JPG, PNG, WEBP, or GIF.");

        var storedName = await UploadedMedia.SaveImageAsync(
            fileStream, GetDirectory(folder), MaxUploadBytes, "Image must be 5 MB or smaller.", cancellationToken);

        var (_, urlPrefix) = Folders[folder];
        return urlPrefix + storedName;
    }

    /// <summary>Deletes a picture from one of the folders above. Any other path is left alone.</summary>
    public void DeleteIfExists(string? imageUrl)
    {
        if (string.IsNullOrWhiteSpace(imageUrl))
            return;

        var relative = imageUrl.TrimStart('\\', '/').Replace('/', Path.DirectorySeparatorChar);
        var physicalPath = Path.GetFullPath(Path.Combine(GetLegacyWwwRoot(), relative));
        var isOwnFile = Folders.Keys.Any(folder => string.Equals(
            Path.GetDirectoryName(physicalPath),
            Path.GetFullPath(GetDirectory(folder)),
            StringComparison.OrdinalIgnoreCase));
        if (isOwnFile && File.Exists(physicalPath))
            File.Delete(physicalPath);
    }

    public string GetDirectory(LegacyMediaFolder folder)
    {
        var (subFolder, _) = Folders[folder];
        return Path.Combine(GetLegacyWwwRoot(), subFolder);
    }

    private string GetLegacyWwwRoot() => _wwwRoot.Path;
}
