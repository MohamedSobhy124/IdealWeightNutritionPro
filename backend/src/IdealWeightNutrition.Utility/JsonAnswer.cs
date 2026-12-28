using System.Globalization;
using System.Text.Json;

namespace IdealWeightNutrition.Utility;

/// <summary>Reads a gateway's answer. Missing or unexpected parts give null instead of an exception.</summary>
internal static class JsonAnswer
{
    /// <summary>An element of kind Undefined when the body is not JSON.</summary>
    public static JsonElement Parse(string? body)
    {
        try
        {
            using var document = JsonDocument.Parse(body ?? string.Empty);
            return document.RootElement.Clone();
        }
        catch (JsonException)
        {
            return default;
        }
    }

    public static bool IsObject(this JsonElement element) => element.ValueKind == JsonValueKind.Object;

    /// <summary>The element at this path, or one of kind Undefined.</summary>
    public static JsonElement At(this JsonElement element, params string[] path)
    {
        foreach (var name in path)
        {
            if (!element.IsObject() || !element.TryGetProperty(name, out element))
                return default;
        }

        return element;
    }

    public static string? Text(this JsonElement element, params string[] path) =>
        element.At(path) is { ValueKind: JsonValueKind.String } text ? text.GetString() : null;

    /// <summary>An amount, whether it was sent as a number or as text.</summary>
    public static decimal? Amount(this JsonElement element, string name)
    {
        var value = element.At(name);
        var text = value.ValueKind switch
        {
            JsonValueKind.Number => value.GetRawText(),
            JsonValueKind.String => value.GetString(),
            _ => null
        };
        return decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var amount) ? amount : null;
    }

    /// <summary>The objects in a list, or nothing when it is missing.</summary>
    public static IEnumerable<JsonElement> List(this JsonElement element, string name) =>
        element.At(name) is { ValueKind: JsonValueKind.Array } list ? list.EnumerateArray().Where(IsObject) : [];

    /// <summary>The start of an answer that could not be understood, for the log.</summary>
    public static string Start(string? body) => body is { Length: > 300 } ? body[..300] + "…" : body ?? string.Empty;
}
