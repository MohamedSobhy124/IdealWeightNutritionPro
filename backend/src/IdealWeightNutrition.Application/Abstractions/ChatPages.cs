namespace IdealWeightNutrition.Application.Abstractions;

public static class ChatPages
{
    private const int MaxLength = 300;

    /// <summary>Only a path of the shop itself, because staff can click on it.</summary>
    public static string? PageOf(string? page)
    {
        if (page is null || !page.StartsWith('/') || page.StartsWith("//", StringComparison.Ordinal) || page.Contains('\\'))
            return null;
        var path = page.Split('?', '#')[0];
        return path.Length > MaxLength ? path[..MaxLength] : path;
    }
}
