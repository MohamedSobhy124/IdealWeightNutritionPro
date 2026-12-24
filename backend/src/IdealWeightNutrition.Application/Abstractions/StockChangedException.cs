namespace IdealWeightNutrition.Application.Abstractions;

/// <summary>Stock moved (a sale, a return, another colleague) since the editor was opened; nothing was saved.</summary>
public sealed class StockChangedException(int currentStock) : InvalidOperationException(
    $"Stock changed to {currentStock} while you were editing, so nothing was saved. Check the count and save again.")
{
    /// <summary>
    /// The count to save. An edited count only replaces the count the editor saw: writing over a newer
    /// one would put sold units back in stock. Null keeps the current count.
    /// </summary>
    public static int Resolve(int current, int? edited, int? seen)
    {
        if (edited is null || edited == current)
            return current;
        return seen == current ? edited.Value : throw new StockChangedException(current);
    }
}
