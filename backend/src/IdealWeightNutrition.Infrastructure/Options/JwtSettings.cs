using System.Text;

namespace IdealWeightNutrition.Infrastructure.Options;

public sealed class JwtSettings
{
    public const string SectionName = "Jwt";

    public string Issuer { get; set; } = "ideal-weight-nutrition";
    public string Audience { get; set; } = "ideal-weight-nutrition-api";
    public string SigningKey { get; set; } = string.Empty;
    public int AccessTokenMinutes { get; set; } = 60;

    /// <summary>
    /// For administrators and employees. Their rights are written into the token, so a removed right
    /// stops working after this long at most. The page renews the token by itself.
    /// </summary>
    public int StaffAccessTokenMinutes { get; set; } = 10;

    public int RefreshTokenDays { get; set; } = 7;

    /// <summary>
    /// Why this key cannot protect a real server, or null when it can. The key in appsettings.json is in
    /// git: whoever knows it can sign in as any administrator.
    /// </summary>
    public string? FindSigningKeyProblem()
    {
        if (string.IsNullOrWhiteSpace(SigningKey))
            return "Jwt:SigningKey is not set.";
        if (Encoding.UTF8.GetByteCount(SigningKey) < 32)
            return "Jwt:SigningKey is shorter than 32 characters.";
        if (SigningKey.StartsWith("DevOnly", StringComparison.OrdinalIgnoreCase)
            || SigningKey.StartsWith("YOUR-", StringComparison.OrdinalIgnoreCase))
            return "Jwt:SigningKey is still the example from the repository.";
        return null;
    }
}
