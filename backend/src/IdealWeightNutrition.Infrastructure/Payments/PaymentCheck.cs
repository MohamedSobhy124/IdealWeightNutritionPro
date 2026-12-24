using IdealWeightNutrition.Utility;

namespace IdealWeightNutrition.Infrastructure.Payments;

public enum PaymentCheckResult
{
    Paid,
    /// <summary>The gateway says it is not paid (yet).</summary>
    NotPaid,
    /// <summary>The gateway says the payment was declined, cancelled or expired.</summary>
    Failed,
    /// <summary>The gateway has no such payment: the customer never tried to pay.</summary>
    NotFound,
    /// <summary>
    /// No usable answer, or a payment that does not match. The customer may have paid, so an order is
    /// never cancelled because of this.
    /// </summary>
    Unclear
}

/// <summary>What a gateway's answer says about one order or service purchase.</summary>
public readonly record struct PaymentCheck(PaymentCheckResult Result, string? Message = null)
{
    public bool IsPaid => Result == PaymentCheckResult.Paid;

    public static PaymentCheck ForGeidea(GeideaPaymentStatusResponse answer, decimal expectedAmount)
    {
        if (!answer.Success)
        {
            return new(
                answer.NotFound ? PaymentCheckResult.NotFound
                    : answer.Answered ? PaymentCheckResult.NotPaid
                    : PaymentCheckResult.Unclear,
                answer.Message);
        }

        if (!answer.IsPaid)
        {
            return new(
                PaymentVerificationRules.GeideaIndicatesDefiniteFailure(answer) ? PaymentCheckResult.Failed : PaymentCheckResult.NotPaid,
                answer.Message);
        }

        if (answer.PaidAmount is not { } paid)
            return new(PaymentCheckResult.Unclear, "Geidea reports a payment without an amount.");

        return PaymentVerificationRules.AmountsMatch(expectedAmount, paid)
            ? new(PaymentCheckResult.Paid, answer.Message)
            : new(PaymentCheckResult.Unclear, "Payment amount does not match the order total.");
    }

    public static PaymentCheck ForTabby(TappyPaymentStatusResponse answer, decimal expectedAmount, string expectedReference)
    {
        if (!answer.Success)
            return new(answer.NotFound ? PaymentCheckResult.NotFound : PaymentCheckResult.Unclear, answer.Message);
        if (!answer.IsPaid)
            return new(PaymentCheckResult.NotPaid, answer.Message);

        var verdict = PaymentVerificationRules.CheckTabbyVerdict(answer, expectedAmount, expectedReference);
        return new(verdict.IsPaid ? PaymentCheckResult.Paid : PaymentCheckResult.Unclear, verdict.Message);
    }

    /// <summary>For a Tamara order that is not approved.</summary>
    public static PaymentCheck ForUnapprovedTamara(TamaraOrderDetailsResponse answer, string? message)
    {
        if (!answer.Success)
            return new(answer.NotFound ? PaymentCheckResult.NotFound : PaymentCheckResult.Unclear, answer.Message ?? message);

        // Captured means the money was taken, although this order is not marked paid.
        return new(
            answer.Status?.Contains("captur", StringComparison.OrdinalIgnoreCase) == true
                ? PaymentCheckResult.Unclear
                : PaymentCheckResult.NotPaid,
            message ?? answer.Message);
    }
}

/// <summary>
/// The number a gateway knows a payment by. Product orders use their order number. Service purchases
/// have their own numbering that starts at 1 as well, so they use a separate range: otherwise order 12
/// and service purchase 12 share one payment. Digits only, because every gateway accepts those.
/// </summary>
public static class GatewayReference
{
    private const int ServiceRange = 900_000_000;

    public static string ForService(int purchaseId) => (ServiceRange + purchaseId).ToString();

    /// <summary>Null when the reference is an order number, or a purchase from before the separate range.</summary>
    public static int? ServicePurchaseId(int reference) =>
        reference > ServiceRange ? reference - ServiceRange : null;
}
