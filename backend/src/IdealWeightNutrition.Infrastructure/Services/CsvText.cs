using System.Text.RegularExpressions;

namespace IdealWeightNutrition.Infrastructure.Services;

/// <summary>One cell of a CSV export. Every export uses it.</summary>
internal static partial class CsvText
{
    /// <summary>
    /// Quoted, so commas and line breaks stay inside the cell. Excel runs text that starts like a
    /// formula, so an apostrophe goes in front of it. Phone and other plain numbers stay as they are.
    /// </summary>
    public static string Cell(string? value)
    {
        var text = value ?? string.Empty;
        if (text.TrimStart() is { Length: > 0 } start
            && (start[0] is '=' or '+' or '-' or '@' || text[0] is '\t' or '\r' or '\n')
            && !PlainNumber().IsMatch(text))
        {
            text = "'" + text;
        }

        return $"\"{text.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
    }

    [GeneratedRegex(@"^[+-]?\d[\d ]*(\.\d+)?$")]
    private static partial Regex PlainNumber();
}
