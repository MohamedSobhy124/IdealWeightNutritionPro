namespace IdealWeightNutrition.Utility;

public class GeideaSettings
{
    public string MerchantPublicKey { get; set; } = string.Empty;
    public string MerchantApiPassword { get; set; } = string.Empty;
    public string BaseUrl { get; set; } = "https://api.geidea.net";
    public bool UseSandbox { get; set; } = true;

    /// <summary>A public address for local tests (such as ngrok), because Geidea refuses localhost.</summary>
    public string? CallbackUrlOverride { get; set; }
}
