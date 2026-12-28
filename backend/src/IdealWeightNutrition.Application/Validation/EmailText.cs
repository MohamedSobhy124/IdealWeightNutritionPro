using System.Text.RegularExpressions;

namespace IdealWeightNutrition.Application.Validation;

/// <summary>The one check of a typed email address.</summary>
public static partial class EmailText
{
    /// <summary>The longest address mail servers accept.</summary>
    private const int MaxLength = 254;

    public static bool IsValid(string? email) =>
        email?.Trim() is { Length: <= MaxLength } address && Address().IsMatch(address);

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$")]
    private static partial Regex Address();
}
