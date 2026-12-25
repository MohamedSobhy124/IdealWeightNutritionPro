using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using IdealWeightNutrition.Utility;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging;

namespace IdealWeightNutrition.Infrastructure.Storage;

/// <summary>
/// Smaller copies of shop pictures, for <c>/images/x.jpg?w=320</c>. A copy is made the first time someone
/// asks for it and kept in <c>App_Data/pictures</c>. The folder can be emptied at any time.
/// </summary>
public sealed class SmallPictures(IWebHostEnvironment environment, ILogger<SmallPictures> logger)
{
    /// <summary>The only widths there are, so nobody can fill the disk. The storefront has the same list.</summary>
    public static readonly int[] Widths = [160, 320, 480, 640, 960, 1280];

    private const long MaxFileBytes = 20 * 1024 * 1024;

    /// <summary>A visitor waits this long for a new copy, then gets the original.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(4);

    private readonly string _folder = Path.Combine(environment.ContentRootPath, "App_Data", "pictures");
    private readonly SemaphoreSlim _workers = new(2);
    private readonly ConcurrentDictionary<string, Lazy<Task<string?>>> _copies = new();

    /// <summary>The path of the copy, or null when the original should be sent.</summary>
    public async Task<string?> FindAsync(IFileInfo original, int width, CancellationToken cancellationToken)
    {
        if (!Widths.Contains(width) || original.PhysicalPath is not { } source || original.Length > MaxFileBytes)
            return null;

        // A replaced file has another time or length, so it gets a new copy.
        var name = NameOf(source, original, width);
        var copy = _copies.GetOrAdd(name, key => new Lazy<Task<string?>>(() => Task.Run(() => MakeAsync(source, key, width))));
        try
        {
            var path = await copy.Value.WaitAsync(Patience, cancellationToken);
            if (path is null || File.Exists(path))
                return path;
            // Somebody emptied the folder. The next visitor gets a new copy.
            _copies.TryRemove(name, out _);
            return null;
        }
        catch (TimeoutException)
        {
            return null;
        }
    }

    private async Task<string?> MakeAsync(string source, string name, int width)
    {
        var target = Path.Combine(_folder, name);
        if (File.Exists(target))
            return target;

        await _workers.WaitAsync();
        try
        {
            var copy = PictureResizer.ToWebP(await File.ReadAllBytesAsync(source), width);
            if (copy is null)
                return null;

            Directory.CreateDirectory(_folder);
            var temporary = $"{target}.{Guid.NewGuid():N}.tmp";
            await File.WriteAllBytesAsync(temporary, copy);
            File.Move(temporary, target, overwrite: true);
            return target;
        }
        catch (Exception ex)
        {
            // A damaged file or a full disk must not cost the customer the picture. Tried again after a restart.
            logger.LogWarning(ex, "Could not make a {Width} px copy of {File}.", width, Path.GetFileName(source));
            return null;
        }
        finally
        {
            _workers.Release();
        }
    }

    private static string NameOf(string source, IFileInfo original, int width)
    {
        var text = string.Create(
            CultureInfo.InvariantCulture, $"{source}|{original.LastModified.UtcTicks}|{original.Length}");
        return $"{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..32]}-{width}.webp";
    }
}
