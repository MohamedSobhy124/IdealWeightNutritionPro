using IdealWeightNutrition.Infrastructure.Security;

namespace IdealWeightNutrition.Application.Tests.Auth;

public class ReturnUrlValidatorTests
{
    private const string Frontend = "https://shop.example.ae/";
    private const string Fallback = "https://shop.example.ae/auth/oauth-callback";

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("https://evil.com/auth/oauth-callback")]
    [InlineData("http://shop.example.ae/auth/oauth-callback")]
    [InlineData("https://shop.example.ae.evil.com/x")]
    [InlineData("https://shop.example.ae:8443/x")]
    [InlineData("https://user@shop.example.ae/x")]
    [InlineData("//evil.com/x")]
    [InlineData("/\\evil.com/x")]
    [InlineData("\\\\evil.com")]
    [InlineData("javascript:alert(1)")]
    [InlineData("/auth\r\nLocation: https://evil.com")]
    public void Unsafe_or_foreign_targets_fall_back_to_default_callback(string? candidate)
    {
        Assert.Equal(Fallback, ReturnUrlValidator.Resolve(candidate, Frontend));
    }

    [Fact]
    public void Relative_path_is_resolved_against_frontend()
    {
        Assert.Equal(
            "https://shop.example.ae/auth/oauth-callback?next=%2Faccount",
            ReturnUrlValidator.Resolve("/auth/oauth-callback?next=%2Faccount", Frontend));
    }

    [Fact]
    public void Same_origin_absolute_url_is_allowed()
    {
        Assert.Equal(
            "https://shop.example.ae/auth/oauth-callback",
            ReturnUrlValidator.Resolve("https://SHOP.example.ae/auth/oauth-callback", Frontend));
    }
}
