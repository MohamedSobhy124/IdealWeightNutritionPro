namespace IdealWeightNutrition.Infrastructure.Storage;

/// <summary>
/// Saves an uploaded picture or video after looking at what the file really is, not at its name.
/// The file gets its final name only once it was accepted, so a refused upload never replaces anything.
/// </summary>
internal static class UploadedMedia
{
    private const int HeaderBytes = 16;

    /// <summary>Saves under a new name and returns that name. The extension follows the content.</summary>
    public static async Task<string> SaveImageAsync(
        Stream content, string directory, long maxBytes, string tooLarge, CancellationToken cancellationToken)
    {
        var name = Guid.NewGuid().ToString("N");
        var extension = string.Empty;
        await SaveAsync(
            content,
            directory,
            header =>
            {
                extension = ImageExtension(header)
                    ?? throw new InvalidOperationException("This file is not a valid image. Use JPG, PNG, WEBP, or GIF.");
                return name + extension;
            },
            maxBytes,
            tooLarge,
            cancellationToken);
        return name + extension;
    }

    /// <summary>Saves over a fixed file name, such as the home banner.</summary>
    public static Task ReplaceAsync(
        Stream content,
        string path,
        Func<byte[], bool> accepts,
        string refused,
        long maxBytes,
        string tooLarge,
        CancellationToken cancellationToken) =>
        SaveAsync(
            content,
            Path.GetDirectoryName(path)!,
            header => accepts(header) ? Path.GetFileName(path) : throw new InvalidOperationException(refused),
            maxBytes,
            tooLarge,
            cancellationToken);

    /// <summary>The text shown with a picture. Its columns hold 500 characters.</summary>
    public static string? Description(string? text) => text?.Trim() switch
    {
        null or "" => null,
        { Length: > 500 } => throw new InvalidOperationException("Image description must be 500 characters or less."),
        var description => description
    };

    public static string? ImageExtension(byte[] header) => header switch
    {
        [0xFF, 0xD8, 0xFF, ..] => ".jpg",
        [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A, ..] => ".png",
        [(byte)'G', (byte)'I', (byte)'F', (byte)'8', (byte)'7' or (byte)'9', (byte)'a', ..] => ".gif",
        [(byte)'R', (byte)'I', (byte)'F', (byte)'F', _, _, _, _, (byte)'W', (byte)'E', (byte)'B', (byte)'P', ..] => ".webp",
        _ => null
    };

    /// <summary>MP4 and MOV name their first block; WEBM starts with a fixed number.</summary>
    public static bool IsVideo(byte[] header) =>
        header is [0x1A, 0x45, 0xDF, 0xA3, ..]
        || (header.Length >= 8
            && System.Text.Encoding.ASCII.GetString(header, 4, 4) is "ftyp" or "moov" or "mdat" or "wide" or "free" or "skip");

    private static async Task SaveAsync(
        Stream content,
        string directory,
        Func<byte[], string> nameFor,
        long maxBytes,
        string tooLarge,
        CancellationToken cancellationToken)
    {
        var header = new byte[HeaderBytes];
        var read = await content.ReadAtLeastAsync(header, HeaderBytes, throwOnEndOfStream: false, cancellationToken);
        header = header[..read];
        var target = Path.Combine(directory, nameFor(header));

        Directory.CreateDirectory(directory);
        var temporary = Path.Combine(directory, $"{Guid.NewGuid():N}.upload");
        try
        {
            await using (var output = File.Create(temporary))
            {
                await output.WriteAsync(header, cancellationToken);
                long total = read;
                var buffer = new byte[81920];
                int count;
                while ((count = await content.ReadAsync(buffer, cancellationToken)) > 0)
                {
                    total += count;
                    if (total > maxBytes)
                        throw new InvalidOperationException(tooLarge);
                    await output.WriteAsync(buffer.AsMemory(0, count), cancellationToken);
                }
            }

            File.Move(temporary, target, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }
}
