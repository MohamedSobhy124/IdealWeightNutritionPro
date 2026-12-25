using System.Buffers.Binary;
using System.IO.Compression;
using System.Net;
using IdealWeightNutrition.Infrastructure.Options;
using IdealWeightNutrition.Infrastructure.Storage;
using IdealWeightNutrition.Utility;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;
using MsOptions = Microsoft.Extensions.Options.Options;

namespace IdealWeightNutrition.Application.Tests.Speed;

/// <summary>PRF-02: smaller copies of shop pictures, and the original whenever a copy would be wrong.</summary>
public sealed class PictureTests : IAsyncLifetime
{
    private readonly string _root = Directory.CreateTempSubdirectory("iwn-pictures-").FullName;
    private readonly HttpClient _client = new();
    private readonly WarningLog _log = new();
    private WebApplication _app = null!;

    private string Copies => Path.Combine(_root, "App_Data", "pictures");

    public async Task InitializeAsync()
    {
        Directory.CreateDirectory(Path.Combine(_root, "wwwroot", "images", "a folder"));
        File.WriteAllText(Path.Combine(_root, "secret.jpg"), "not for visitors");
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { ContentRootPath = _root });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Logging.ClearProviders().AddProvider(_log);
        builder.Services.AddSingleton(MsOptions.Create(new LegacyStorageOptions { WwwRootPath = Path.Combine(_root, "wwwroot") }));
        builder.Services.AddSingleton<LegacyWwwRootPathResolver>();
        builder.Services.AddSingleton<SmallPictures>();
        _app = builder.Build();
        _app.UseLegacyMediaStaticFiles();
        await _app.StartAsync();
        _client.BaseAddress = new Uri(_app.Urls.Single());
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _app.DisposeAsync();
        Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public async Task A_smaller_copy_is_made_once_and_kept()
    {
        Save("a folder/big photo.jpg", Photo(800, 600, ImageFormat.Jpeg));

        var first = await _client.GetAsync("/images/a%20folder/big%20photo.jpg?w=320");
        var again = await _client.GetAsync("/images/a%20folder/big%20photo.jpg?w=320");

        var bytes = await first.Content.ReadAsByteArrayAsync();
        Assert.Equal("image/webp", first.Content.Headers.ContentType!.MediaType);
        Assert.Equal((320, 240), (PictureInfo.Read(bytes)!.Value.Width, PictureInfo.Read(bytes)!.Value.Height));
        Assert.Contains("immutable", first.Headers.CacheControl!.ToString());
        Assert.Equal(bytes, await again.Content.ReadAsByteArrayAsync());
        Assert.Single(Directory.GetFiles(Copies));
    }

    [Fact]
    public async Task A_replaced_picture_gets_a_new_copy()
    {
        Save("x.jpg", Photo(800, 600, ImageFormat.Jpeg));
        var before = await _client.GetByteArrayAsync("/images/x.jpg?w=160");
        Save("x.jpg", Photo(600, 800, ImageFormat.Jpeg));

        var after = await _client.GetByteArrayAsync("/images/x.jpg?w=160");

        Assert.Equal(120, PictureInfo.Read(before)!.Value.Height);
        Assert.Equal(213, PictureInfo.Read(after)!.Value.Height);
    }

    [Theory]
    [InlineData("")]
    [InlineData("?w=321")]
    [InlineData("?w=100000")]
    [InlineData("?w=abc")]
    public async Task The_original_is_sent_for_any_other_width(string query)
    {
        var photo = Photo(800, 600, ImageFormat.Jpeg);
        Save("x.jpg", photo);

        var answer = await _client.GetAsync("/images/x.jpg" + query);

        Assert.Equal("image/jpeg", answer.Content.Headers.ContentType!.MediaType);
        Assert.Equal(photo, await answer.Content.ReadAsByteArrayAsync());
        Assert.Equal(query == "" ? 365 : 1, answer.Headers.CacheControl!.MaxAge!.Value.Days);
        Assert.False(Directory.Exists(Copies));
    }

    [Fact]
    public async Task A_picture_is_never_made_wider_than_it_is()
    {
        Save("x.jpg", Photo(800, 600, ImageFormat.Jpeg));

        Assert.Equal(800, PictureInfo.Read(await _client.GetByteArrayAsync("/images/x.jpg?w=1280"))!.Value.Width);
    }

    [Theory]
    [InlineData("/images/missing.jpg?w=320")]
    [InlineData("/images/..%2f..%2fsecret.jpg?w=320")]
    [InlineData("/images/../../secret.jpg?w=320")]
    [InlineData("/images/a%20folder?w=320")]
    public async Task Nothing_outside_the_picture_folder_can_be_read(string address) =>
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync(address)).StatusCode);

    [Fact]
    public async Task A_damaged_picture_is_sent_as_it_is()
    {
        // The size can still be read, the picture itself cannot.
        byte[] damaged = [.. Photo(800, 600, ImageFormat.Jpeg)[..200], .. new byte[4000]];
        Save("x.jpg", damaged);

        var answer = await _client.GetAsync("/images/x.jpg?w=320");
        Assert.Equal(damaged, await answer.Content.ReadAsByteArrayAsync());
        // A stand-in, so browsers ask again soon: the smaller copy may only have been late.
        Assert.Equal(TimeSpan.FromDays(1), answer.Headers.CacheControl!.MaxAge);
        Assert.Contains("Could not make a 320 px copy of x.jpg", Assert.Single(_log.Lines));
    }

    [Fact]
    public void A_png_is_copied_only_when_nothing_shows_through()
    {
        var solid = PictureResizer.ToWebP(Png(400, 400, alpha: 255), 160);

        Assert.Equal((160, 160), (PictureInfo.Read(solid)!.Value.Width, PictureInfo.Read(solid)!.Value.Height));
        Assert.Null(PictureResizer.ToWebP(Png(400, 400, alpha: 120), 160));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_photo_turned_by_its_camera_data_is_left_alone(bool littleEndian)
    {
        var photo = Photo(800, 600, ImageFormat.Jpeg);
        var turned = WithOrientation(photo, 6, littleEndian);
        var normal = WithOrientation(photo, 1, littleEndian);

        Assert.Equal((800, 600, 6), (PictureInfo.Read(turned)!.Value.Width, PictureInfo.Read(turned)!.Value.Height,
            PictureInfo.Read(turned)!.Value.Orientation));
        Assert.Null(PictureResizer.ToWebP(turned, 320));
        Assert.NotNull(PictureResizer.ToWebP(normal, 320));
    }

    [Fact]
    public void Files_that_are_no_picture_have_no_size()
    {
        Assert.Null(PictureInfo.Read("GIF89a and then some more text to be long enough"u8));
        Assert.Null(PictureInfo.Read([]));
        Assert.Null(PictureInfo.Read([0xFF, 0xD8, .. new byte[60]]));
        Assert.Null(PictureResizer.ToWebP(new byte[5000], 320));
    }

    private void Save(string name, byte[] bytes) => File.WriteAllBytes(Path.Combine(_root, "wwwroot", "images", name), bytes);

    /// <summary>Coloured blocks, so the file has something to compress.</summary>
    private static byte[] Photo(int width, int height, ImageFormat format)
    {
        QuestPDF.Settings.License = LicenseType.Community;
        return Document.Create(d => d.Page(page =>
        {
            page.Size(width, height);
            page.Margin(0);
            page.Content().Column(column =>
            {
                for (var i = 0; i < 10; i++)
                    column.Item().Height(height / 10f).Background($"#{i * 25:X2}{255 - i * 20:X2}80").Text($"Row {i}").FontSize(20);
            });
        })).GenerateImages(new ImageGenerationSettings
        {
            ImageFormat = format, ImageCompressionQuality = ImageCompressionQuality.Best, RasterDpi = 72
        }).First();
    }

    /// <summary>A PNG with an alpha channel. The colours differ from dot to dot, so it does not compress to nothing.</summary>
    private static byte[] Png(int width, int height, byte alpha)
    {
        using var file = new MemoryStream();
        file.Write([0x89, (byte)'P', (byte)'N', (byte)'G', 13, 10, 26, 10]);
        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        (header[8], header[9]) = (8, 6);
        Block("IHDR"u8, header);
        using var pixels = new MemoryStream();
        using (var zip = new ZLibStream(pixels, CompressionLevel.Fastest, leaveOpen: true))
        {
            var random = new Random(1);
            for (var y = 0; y < height; y++)
            {
                zip.WriteByte(0);
                for (var x = 0; x < width; x++)
                    zip.Write([(byte)random.Next(256), (byte)(x / 2), (byte)(y / 2), alpha]);
            }
        }

        Block("IDAT"u8, pixels.ToArray());
        Block("IEND"u8, []);
        return file.ToArray();

        void Block(ReadOnlySpan<byte> kind, byte[] data)
        {
            var number = new byte[4];
            BinaryPrimitives.WriteInt32BigEndian(number, data.Length);
            file.Write(number);
            byte[] body = [.. kind, .. data];
            file.Write(body);
            BinaryPrimitives.WriteUInt32BigEndian(number, Checksum(body));
            file.Write(number);
        }
    }

    private static uint Checksum(byte[] data)
    {
        var sum = uint.MaxValue;
        foreach (var value in data)
        {
            sum ^= value;
            for (var bit = 0; bit < 8; bit++)
                sum = (sum & 1) == 1 ? (sum >> 1) ^ 0xEDB88320 : sum >> 1;
        }

        return ~sum;
    }

    private static byte[] WithOrientation(byte[] jpeg, byte orientation, bool littleEndian)
    {
        byte[] camera = littleEndian
            ? [(byte)'I', (byte)'I', 42, 0, 8, 0, 0, 0, 1, 0, 0x12, 0x01, 3, 0, 1, 0, 0, 0, orientation, 0, 0, 0, 0, 0, 0, 0]
            : [(byte)'M', (byte)'M', 0, 42, 0, 0, 0, 8, 0, 1, 0x01, 0x12, 0, 3, 0, 0, 0, 1, 0, orientation, 0, 0, 0, 0, 0, 0];
        return [0xFF, 0xD8, 0xFF, 0xE1, 0, (byte)(camera.Length + 8), .. "Exif\0\0"u8, .. camera, .. jpeg[2..]];
    }

    private sealed class WarningLog : ILoggerProvider, ILogger
    {
        public System.Collections.Concurrent.ConcurrentQueue<string> Lines { get; } = new();
        public ILogger CreateLogger(string categoryName) => this;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Warning;
        public void Dispose() { }

        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? exception, Func<TState, Exception?, string> text)
        {
            if (IsEnabled(level))
                Lines.Enqueue($"{text(state, exception)} {exception}");
        }
    }
}
