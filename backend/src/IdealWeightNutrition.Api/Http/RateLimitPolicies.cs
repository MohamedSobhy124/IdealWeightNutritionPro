namespace IdealWeightNutrition.Api.Http;

public static class RateLimitPolicies
{
    public const string Auth = "auth";
    public const string PublicForms = "public-forms";
    public const string Api = "api";

    /// <summary>Guest "track order" (emails the secure order link). Own bucket so page traffic can't exhaust it.</summary>
    public const string OrderLookup = "order-lookup";

    /// <summary>Everything that says whether a promo code works.</summary>
    public const string PromoCodes = "promo-codes";

    /// <summary>Session renewal and logout.</summary>
    public const string Sessions = "sessions";

    /// <summary>One order, its invoice and its payment.</summary>
    public const string Orders = "orders";

    /// <summary>Return requests.</summary>
    public const string Returns = "returns";

    /// <summary>Messages of customers in the live chat.</summary>
    public const string Chat = "chat";
}
