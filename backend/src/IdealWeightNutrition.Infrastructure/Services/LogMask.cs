namespace IdealWeightNutrition.Infrastructure.Services;

/// <summary>Personal data in log lines, shortened so staff can still recognise it.</summary>
internal static class LogMask
{
    /// <summary>"sara@example.com" becomes "s***@example.com".</summary>
    public static string Email(string? email)
    {
        var text = email?.Trim() ?? string.Empty;
        var at = text.LastIndexOf('@');
        return at > 0 ? $"{text[0]}***{text[at..]}" : "***";
    }
}
