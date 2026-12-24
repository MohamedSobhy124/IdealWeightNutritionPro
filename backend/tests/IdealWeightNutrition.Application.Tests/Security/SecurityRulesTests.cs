using System.Net;
using System.Security.Cryptography;
using System.Text;
using IdealWeightNutrition.Api.Authorization;
using IdealWeightNutrition.Api.Http;
using IdealWeightNutrition.Application.Errors;
using IdealWeightNutrition.Infrastructure.Options;
using IdealWeightNutrition.Infrastructure.Services;
using IdealWeightNutrition.Infrastructure.Storage;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Logging.Abstractions;
using MsOptions = Microsoft.Extensions.Options.Options;

namespace IdealWeightNutrition.Application.Tests.Security;

/// <summary>The small rules behind SEC-06 to SEC-09, SEC-15, SEC-17, SEC-18, SEC-21 and SEC-22.</summary>
public sealed class SecurityRulesTests
{
    [Theory]
    // Directly from a customer: whatever the customer wrote in the header does not count.
    [InlineData("203.0.113.9", "1.1.1.1", null, "203.0.113.9")]
    [InlineData("127.0.0.1", "203.0.113.9", null, "203.0.113.9")]
    [InlineData("10.1.2.3", "1.1.1.1, 203.0.113.9, 10.0.0.7", null, "203.0.113.9")]
    // A CDN counts as the customer until its range is named in the settings.
    [InlineData("10.1.2.3", "203.0.113.9, 198.51.100.4", null, "198.51.100.4")]
    [InlineData("10.1.2.3", "203.0.113.9, 198.51.100.4", "198.51.100.0/24", "203.0.113.9")]
    [InlineData("10.1.2.3", "203.0.113.9, 198.51.100.4", "198.51.100.4", "203.0.113.9")]
    public async Task The_customer_address_is_read_only_as_far_as_known_servers(
        string connection, string header, string? extra, string expected)
    {
        var options = new ForwardedHeadersOptions();
        TrustedProxies.Apply(options, extra is null ? [] : [extra]);
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = IPAddress.Parse(connection);
        context.Request.Headers["X-Forwarded-For"] = header;

        await new ForwardedHeadersMiddleware(_ => Task.CompletedTask, NullLoggerFactory.Instance, MsOptions.Create(options)).Invoke(context);

        Assert.Equal(expected, context.Connection.RemoteIpAddress!.ToString());
    }

    [Theory]
    [InlineData("203.0.113.9", "203.0.113.9")]
    [InlineData("::ffff:203.0.113.9", "203.0.113.9")]
    [InlineData("2001:db8:1:2:aaaa::1", "2001:db8:1:2::/64")]
    [InlineData("2001:db8:1:2:bbbb::9", "2001:db8:1:2::/64")]
    public void Request_limits_count_one_customer_once(string address, string key) =>
        Assert.Equal(key, RateLimitingExtensions.AddressKey(IPAddress.Parse(address)));

    [Fact]
    public void Only_messages_written_by_the_shop_reach_the_caller()
    {
        Assert.True(Caught(() => new LegacyImageStorage(null!).SaveAsync(default, Stream.Null, "a.exe").GetAwaiter().GetResult()).IsForCaller());
        Assert.False(Caught(() => Enumerable.Empty<int>().First()).IsForCaller());
        Assert.False(Caught(() => throw new ArgumentException("x")).IsForCaller());

        static Exception Caught(Action action) => Record.Exception(action)!;
    }

    [Theory]
    [InlineData("Whey, 2kg", "\"Whey, 2kg\"")]
    [InlineData("5\" jar", "\"5\"\" jar\"")]
    [InlineData("=HYPERLINK(\"x\")", "\"'=HYPERLINK(\"\"x\"\")\"")]
    [InlineData("  =1+1", "\"'  =1+1\"")]
    [InlineData("@SUM(A1)", "\"'@SUM(A1)\"")]
    [InlineData("-1+cmd|' /C calc'!A0", "\"'-1+cmd|' /C calc'!A0\"")]
    [InlineData("\t=1", "\"'\t=1\"")]
    [InlineData("+971 50 000 0000", "\"+971 50 000 0000\"")]
    [InlineData("-12.50", "\"-12.50\"")]
    [InlineData(null, "\"\"")]
    public void Exported_cells_never_start_a_formula(string? value, string cell) => Assert.Equal(cell, CsvText.Cell(value));

    [Theory]
    [InlineData("sara@example.com", "s***@example.com")]
    [InlineData("not-an-email", "***")]
    [InlineData(null, "***")]
    public void Log_lines_hide_the_email(string? email, string expected) => Assert.Equal(expected, LogMask.Email(email));

    [Theory]
    [InlineData("Sara", "Sara")]
    [InlineData("sara@example.com", "Customer")]
    [InlineData(" ", "Customer")]
    public void Reviews_never_show_an_email_as_the_name(string name, string shown) =>
        Assert.Equal(shown, ReviewService.PublicName(name, "Customer"));

    [Fact]
    public void Google_sign_in_is_finished_only_by_the_browser_that_started_it()
    {
        var verifier = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        var challenge = WebEncoders.Base64UrlEncode(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));

        Assert.True(SignInProof.IsChallenge(challenge));
        Assert.True(SignInProof.Matches(verifier, challenge));
        Assert.False(SignInProof.Matches(WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32)), challenge));
        Assert.False(SignInProof.Matches(null, challenge));
        Assert.False(SignInProof.Matches("", challenge));
        Assert.False(SignInProof.IsChallenge(""));
        Assert.False(SignInProof.IsChallenge(new string('=', 43)));
    }

    [Fact]
    public void A_payment_key_opens_one_payment_only()
    {
        var keys = new PaymentKeyService(new EphemeralDataProtectionProvider());
        Assert.True(keys.OpensOrder(7, keys.ForOrder(7)));
        Assert.True(keys.OpensServicePurchase(7, keys.ForServicePurchase(7)));
        Assert.False(keys.OpensOrder(8, keys.ForOrder(7)));
        Assert.False(keys.OpensOrder(7, keys.ForServicePurchase(7)));
        Assert.False(keys.OpensServicePurchase(7, keys.ForOrder(7)));
        Assert.False(keys.OpensOrder(7, "made-up"));
        Assert.False(keys.OpensOrder(7, null));
    }
}

/// <summary>SEC-08 and SEC-20: what a file is decides, and only the shop's own pictures are deleted.</summary>
public sealed class UploadTests : IDisposable
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4, 5, 6, 7, 8, 9];

    private readonly string _root = Directory.CreateTempSubdirectory("iwn-upload-tests-").FullName;
    private readonly LegacyImageStorage _storage;

    public UploadTests() =>
        _storage = new LegacyImageStorage(new LegacyWwwRootPathResolver(null!, MsOptions.Create(new LegacyStorageOptions { WwwRootPath = _root })));

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public async Task A_picture_is_stored_under_the_type_it_really_has()
    {
        var url = await _storage.SaveAsync(LegacyMediaFolder.Brands, new MemoryStream(Png), "logo.jpg");
        Assert.EndsWith(".png", url);
        Assert.Equal(Png, await File.ReadAllBytesAsync(Path.Combine(_root, url.TrimStart('\\'))));
    }

    [Theory]
    [InlineData("page.png", "<html><script>alert(1)</script></html>")]
    [InlineData("tiny.png", "")]
    public async Task A_file_that_only_looks_like_a_picture_is_refused(string name, string content)
    {
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _storage.SaveAsync(LegacyMediaFolder.Brands, new MemoryStream(Encoding.UTF8.GetBytes(content)), name));
        Assert.StartsWith("This file is not a valid image.", error.Message);
        Assert.Empty(Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task A_refused_or_too_large_upload_leaves_the_old_banner_in_place()
    {
        var banner = Path.Combine(_root, "banner.mp4");
        await File.WriteAllTextAsync(banner, "old");
        Task Replace(byte[] content) => UploadedMedia.ReplaceAsync(
            new MemoryStream(content), banner, UploadedMedia.IsVideo, "not a video", maxBytes: 100, "too large", default);

        Assert.Equal("not a video", (await Assert.ThrowsAsync<InvalidOperationException>(() => Replace(Png))).Message);
        Assert.Equal("too large", (await Assert.ThrowsAsync<InvalidOperationException>(() => Replace(Video(200)))).Message);
        Assert.Equal("old", await File.ReadAllTextAsync(banner));

        await Replace(Video(50));
        Assert.Equal(50, new FileInfo(banner).Length);
        Assert.Equal([banner], Directory.EnumerateFiles(_root));
    }

    [Theory]
    [InlineData(@"\images\brands\a.png", true)]
    [InlineData("/images/brands/a.png", true)]
    [InlineData(@"\images\brands\..\..\settings.json", false)]
    [InlineData("settings.json", false)]
    [InlineData("https://example.com/images/brands/a.png", false)]
    public void Only_the_shops_own_pictures_are_deleted(string address, bool deleted)
    {
        var folder = Directory.CreateDirectory(Path.Combine(_root, "images", "brands"));
        var picture = Path.Combine(folder.FullName, "a.png");
        var settings = Path.Combine(_root, "settings.json");
        File.WriteAllText(picture, "p");
        File.WriteAllText(settings, "s");

        _storage.DeleteIfExists(address);

        Assert.Equal(!deleted, File.Exists(picture));
        Assert.True(File.Exists(settings));
    }

    private static byte[] Video(int length)
    {
        var bytes = new byte[length];
        "\0\0\0\u0018ftypmp42"u8.CopyTo(bytes);
        return bytes;
    }
}
