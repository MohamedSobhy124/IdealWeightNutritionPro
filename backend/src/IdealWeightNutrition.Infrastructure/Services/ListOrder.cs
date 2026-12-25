using System.Linq.Expressions;

namespace IdealWeightNutrition.Infrastructure.Services;

/// <summary>Sorts a staff list over all its rows, so the first page really holds the first ones.</summary>
internal static class ListOrder
{
    public static bool Descending(string? dir) => string.Equals(dir, "desc", StringComparison.OrdinalIgnoreCase);

    public static IOrderedQueryable<T> By<T, TKey>(
        this IQueryable<T> rows, Expression<Func<T, TKey>> key, bool descending) =>
        descending ? rows.OrderByDescending(key) : rows.OrderBy(key);
}
