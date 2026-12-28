using Microsoft.Extensions.Logging;

namespace IdealWeightNutrition.Infrastructure.Payments;

internal static class PaymentLog
{
    /// <summary>What the gateway or the settings say is for the log; the customer gets one plain sentence.</summary>
    public static InvalidOperationException PaymentNotStarted(this ILogger logger, string gateway, string? reason)
    {
        logger.LogWarning("{Gateway} payment could not be started: {Reason}", gateway, reason);
        return new InvalidOperationException(CallerErrors.PaymentNotStarted);
    }

    /// <summary>Writes down why a payment could not be confirmed or ruled out.</summary>
    public static PaymentCheck LogUnclear(this ILogger logger, PaymentCheck check, PaymentTarget target)
    {
        if (check.Result == PaymentCheckResult.Unclear)
        {
            logger.LogWarning(
                "The payment of {EntityType} {EntityId} could not be confirmed or ruled out: {Message}",
                target.Kind, target.Id, check.Message);
        }

        return check;
    }
}
