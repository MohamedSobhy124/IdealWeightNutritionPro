namespace IdealWeightNutrition.Utility;

/// <summary>Amounts are in AED with two decimals. Prices in the shop include VAT.</summary>
public static class Prices
{
    public const decimal VatRate = 0.05m;

    public static decimal Round(decimal amount) => Math.Round(amount, 2, MidpointRounding.AwayFromZero);

    /// <summary>The part of an amount that is VAT.</summary>
    public static decimal VatIn(decimal amount) => Round(amount * VatRate / (1 + VatRate));

    /// <summary>What a customer saves, in percent of the normal price with one decimal.</summary>
    public static decimal PercentOff(decimal normal, decimal price) =>
        normal > 0 ? Math.Round((normal - price) / normal * 100, 1) : 0;
}
