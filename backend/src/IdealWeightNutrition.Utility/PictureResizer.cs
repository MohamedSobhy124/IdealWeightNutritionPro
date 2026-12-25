using System.Buffers.Binary;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;

namespace IdealWeightNutrition.Utility;

/// <summary>What the first bytes of a picture say about it. <c>Orientation</c> 1 means "not turned".</summary>
public readonly record struct PictureInfo(int Width, int Height, bool MayBeSeeThrough, int Orientation = 1)
{
    /// <summary>Reads JPG, PNG and WebP. Null for anything else, or when the size cannot be found.</summary>
    public static PictureInfo? Read(ReadOnlySpan<byte> data)
    {
        try
        {
            if (data.Length < 30)
                return null;
            if (data[0] == 0x89 && data[1..4].SequenceEqual("PNG"u8))
                return ReadPng(data);
            if (data[..4].SequenceEqual("RIFF"u8) && data[8..12].SequenceEqual("WEBP"u8))
                return ReadWebP(data);
            return data[0] == 0xFF && data[1] == 0xD8 ? ReadJpeg(data) : null;
        }
        catch (ArgumentOutOfRangeException)
        {
            // The file ends in the middle of a header.
            return null;
        }
        catch (IndexOutOfRangeException)
        {
            return null;
        }
    }

    private static PictureInfo ReadPng(ReadOnlySpan<byte> data)
    {
        // Colour types 4 and 6 hold transparency; a palette (3) can have it in a separate block.
        var colourType = data[25];
        return new PictureInfo(
            BinaryPrimitives.ReadInt32BigEndian(data[16..]),
            BinaryPrimitives.ReadInt32BigEndian(data[20..]),
            colourType is 3 or 4 or 6);
    }

    private static PictureInfo? ReadWebP(ReadOnlySpan<byte> data)
    {
        var kind = data[12..16];
        if (kind.SequenceEqual("VP8X"u8))
        {
            // Bit 2: animated. Resizing would keep the first frame only.
            if ((data[20] & 0x02) != 0)
                return null;
            return new PictureInfo(1 + ReadThreeBytes(data[24..]), 1 + ReadThreeBytes(data[27..]), (data[20] & 0x10) != 0);
        }

        if (kind.SequenceEqual("VP8L"u8))
        {
            var bits = BinaryPrimitives.ReadUInt32LittleEndian(data[21..]);
            return new PictureInfo((int)(bits & 0x3FFF) + 1, (int)((bits >> 14) & 0x3FFF) + 1, true);
        }

        return kind.SequenceEqual("VP8 "u8)
            ? new PictureInfo(
                BinaryPrimitives.ReadUInt16LittleEndian(data[26..]) & 0x3FFF,
                BinaryPrimitives.ReadUInt16LittleEndian(data[28..]) & 0x3FFF,
                false)
            : null;
    }

    private static int ReadThreeBytes(ReadOnlySpan<byte> data) => data[0] | data[1] << 8 | data[2] << 16;

    private static PictureInfo? ReadJpeg(ReadOnlySpan<byte> data)
    {
        var orientation = 1;
        var at = 2;
        while (at + 4 <= data.Length)
        {
            if (data[at] != 0xFF)
                return null;
            var marker = data[at + 1];
            if (marker == 0xFF)
            {
                at++;
                continue;
            }

            var length = BinaryPrimitives.ReadUInt16BigEndian(data[(at + 2)..]);
            // C0 to CF hold the size, except C4, C8 and CC.
            if (marker is >= 0xC0 and <= 0xCF and not (0xC4 or 0xC8 or 0xCC))
            {
                return new PictureInfo(
                    BinaryPrimitives.ReadUInt16BigEndian(data[(at + 7)..]),
                    BinaryPrimitives.ReadUInt16BigEndian(data[(at + 5)..]),
                    false,
                    orientation);
            }

            if (marker == 0xE1 && data[(at + 4)..].StartsWith("Exif\0\0"u8))
                orientation = ReadOrientation(data.Slice(at + 10, length - 8));
            at += 2 + length;
        }

        return null;
    }

    private static int ReadOrientation(ReadOnlySpan<byte> tiff)
    {
        var little = tiff[0] == 'I';
        ushort Short(ReadOnlySpan<byte> s) =>
            little ? BinaryPrimitives.ReadUInt16LittleEndian(s) : BinaryPrimitives.ReadUInt16BigEndian(s);
        var start = little
            ? BinaryPrimitives.ReadInt32LittleEndian(tiff[4..])
            : BinaryPrimitives.ReadInt32BigEndian(tiff[4..]);
        for (int i = 0, count = Short(tiff[start..]); i < count; i++)
        {
            var entry = tiff[(start + 2 + i * 12)..];
            if (Short(entry) == 0x0112)
                return Short(entry[8..]);
        }

        return 1;
    }
}

/// <summary>Makes a smaller WebP copy of a picture, with the drawing engine of the invoice library.</summary>
public static class PictureResizer
{
    /// <summary>Larger pictures would take too much memory. A phone photo has 12 to 24 million dots.</summary>
    private const long MaxDots = 40_000_000;

    static PictureResizer() => QuestPDF.Settings.License = LicenseType.Community;

    /// <summary>
    /// Never wider than the picture itself. Null when the picture should be sent as it is: it is turned by
    /// its camera data, has see-through parts (the copy has none), or a copy would not be smaller.
    /// </summary>
    public static byte[]? ToWebP(byte[] picture, int width)
    {
        if (PictureInfo.Read(picture) is not { } info
            || info.Orientation != 1
            || info.Width <= 0
            || info.Height <= 0
            || (long)info.Width * info.Height > MaxDots)
            return null;

        width = Math.Min(width, info.Width);
        var height = Math.Max(1, (int)Math.Round((double)info.Height * width / info.Width));
        var copy = Draw(picture, width, height, "#FFFFFF");
        // Something shows through when another background gives another picture.
        if (info.MayBeSeeThrough && !copy.AsSpan().SequenceEqual(Draw(picture, width, height, "#000000")))
            return null;
        return copy.Length < picture.Length ? copy : null;
    }

    private static byte[] Draw(byte[] picture, int width, int height, string background) =>
        Document
            .Create(document => document.Page(page =>
            {
                page.Size(width, height);
                page.Margin(0);
                page.PageColor(background);
                page.Content().Image(picture).FitUnproportionally().UseOriginalImage();
            }))
            .GenerateImages(new ImageGenerationSettings
            {
                ImageFormat = ImageFormat.Webp,
                ImageCompressionQuality = ImageCompressionQuality.High,
                // One dot per point, so the page size above is the picture size.
                RasterDpi = 72
            })
            .First();
}
