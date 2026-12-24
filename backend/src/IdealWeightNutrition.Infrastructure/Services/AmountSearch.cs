using System.Globalization;

namespace IdealWeightNutrition.Infrastructure.Services;

/// <summary>
/// Turns a typed amount into a range the database can compare. "204" finds 204.00 to 204.99,
/// "204.5" finds 204.50 to 204.59, and "204.50" finds exactly that.
/// </summary>
internal static class AmountSearch
{
    private const decimal HalfCent = 0.005m;
    private const decimal Largest = 1_000_000_000m;

    public static bool TryParse(string term, out double from, out double to)
    {
        from = to = 0;
        const NumberStyles style = NumberStyles.AllowDecimalPoint | NumberStyles.AllowThousands;
        if (!decimal.TryParse(term, style, CultureInfo.InvariantCulture, out var amount) || amount > Largest)
            return false;

        var point = term.IndexOf('.');
        var decimals = point < 0 ? 0 : term.Length - point - 1;
        var step = decimals switch { 0 => 1m, 1 => 0.1m, _ => 0.01m };

        from = (double)(amount - HalfCent);
        to = (double)(amount + step - HalfCent);
        return true;
    }
}
