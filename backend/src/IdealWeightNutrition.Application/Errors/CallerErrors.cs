namespace IdealWeightNutrition.Application.Errors;

/// <summary>
/// Services report problems the caller can fix with an <see cref="InvalidOperationException"/>, whose
/// message is shown on screen. .NET, Entity Framework and the payment helpers throw the same type with
/// internal details, so only messages written by the shop's own services count.
/// </summary>
public static class CallerErrors
{
    public const string PaymentNotStarted =
        "The payment could not be started. Please try again or choose another payment method.";

    public static bool IsForCaller(this Exception exception) =>
        exception is InvalidOperationException
        && exception.Source is { } source
        && source.StartsWith("IdealWeightNutrition.", StringComparison.Ordinal)
        && source != "IdealWeightNutrition.Utility";
}
