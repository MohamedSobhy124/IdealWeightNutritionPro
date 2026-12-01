namespace IdealWeightNutrition.Api.Http;

public static class RateLimitPolicies
{
    public const string Auth = "auth";
    public const string PublicForms = "public-forms";
    public const string Api = "api";

    /// <summary>Guest "track order" (emails the secure order link). Own bucket so page traffic can't exhaust it.</summary>
    public const string OrderLookup = "order-lookup";
}
