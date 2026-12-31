using System.Text.Json;
using IdealWeightNutrition.Infrastructure.Options;

namespace IdealWeightNutrition.Application.Tests.Security;

/// <summary>SUS-02: the API does not start in production with a sign-in key that others can know.</summary>
public sealed class SigningKeyTests
{
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("too-short")]
    [InlineData("YOUR-32-CHAR-OR-LONGER-RANDOM-SECRET")]
    public void Unsafe_keys_are_refused(string key) =>
        Assert.NotNull(new JwtSettings { SigningKey = key }.FindSigningKeyProblem());

    [Fact]
    public void A_random_key_is_accepted() =>
        Assert.Null(new JwtSettings { SigningKey = Convert.ToBase64String(new byte[48]) }.FindSigningKeyProblem());

    [Theory]
    [InlineData("appsettings.json")]
    [InlineData("appsettings.Development.json")]
    public void The_keys_in_git_are_refused(string file)
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !Directory.Exists(Path.Combine(folder.FullName, "src", "IdealWeightNutrition.Api")))
            folder = folder.Parent;
        Assert.NotNull(folder);

        using var settings = JsonDocument.Parse(
            File.ReadAllText(Path.Combine(folder.FullName, "src", "IdealWeightNutrition.Api", file)));
        var key = settings.RootElement.GetProperty("Jwt").GetProperty("SigningKey").GetString()!;

        Assert.NotNull(new JwtSettings { SigningKey = key }.FindSigningKeyProblem());
    }
}
