using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace IdealWeightNutrition.Infrastructure.Services;

/// <summary>How the CSV exports are written.</summary>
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

    /// <summary>One line. Amounts have two decimals, and null is an empty cell.</summary>
    public static string Row(params object?[] cells) => string.Join(',', cells.Select(cell => cell switch
    {
        null => string.Empty,
        string text => Cell(text),
        decimal amount => amount.ToString("F2", CultureInfo.InvariantCulture),
        DateTime time => time.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
        bool yes => yes ? "Yes" : "No",
        _ => Convert.ToString(cell, CultureInfo.InvariantCulture)
    }));

    /// <summary>The whole file, marked as UTF-8 so that Excel shows Arabic.</summary>
    public static byte[] File(string header, IEnumerable<string> rows)
    {
        var text = new StringBuilder().AppendLine(header);
        foreach (var row in rows)
            text.AppendLine(row);
        return [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(text.ToString())];
    }

    [GeneratedRegex(@"^[+-]?\d[\d ]*(\.\d+)?$")]
    private static partial Regex PlainNumber();
}
