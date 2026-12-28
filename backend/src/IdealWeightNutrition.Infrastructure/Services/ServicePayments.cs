using IdealWeightNutrition.Domain.Constants;
using IdealWeightNutrition.Domain.Services;

namespace IdealWeightNutrition.Infrastructure.Services;

/// <summary>What was really paid for a service.</summary>
internal static class ServicePayments
{
    /// <summary>The word for a paid service purchase. Some old ones have <see cref="PaymentStatuses.Paid"/>.</summary>
    public const string Approved = "Approved";

    public static bool IsPaid(string? paymentStatus) => paymentStatus is Approved or PaymentStatuses.Paid;

    /// <summary>
    /// Until the payment is confirmed, <see cref="ServicePurchase.AmountPaid"/> holds the amount the
    /// customer was asked to pay, because the payment providers' answers are checked against it.
    /// </summary>
    public static decimal PaidAmount(this ServicePurchase purchase) =>
        IsPaid(purchase.PaymentStatus) || purchase.PaymentStatus == PaymentStatuses.Refunded ? purchase.AmountPaid : 0;
}
