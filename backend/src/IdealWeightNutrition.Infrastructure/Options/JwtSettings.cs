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
}
