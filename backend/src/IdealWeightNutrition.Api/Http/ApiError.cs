using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using FluentValidation.Results;

namespace IdealWeightNutrition.Api.Http;

/// <summary>The one shape of every error answer. Screens show the first sentence under "errors".</summary>
public sealed class ApiError
{
    /// <summary>The key for sentences about the whole request. FastEndpoints uses the same one.</summary>
    private const string General = "generalErrors";

    public required int StatusCode { get; init; }

    /// <summary>The first of the sentences.</summary>
    public required string Message { get; init; }

    /// <summary>The sentences by request field, or under "generalErrors".</summary>
    public required IReadOnlyDictionary<string, string[]> Errors { get; init; }

    /// <summary>Only with an unexpected error: its details are in the log under this number.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Reference { get; init; }

    /// <summary>Only when the caller has to wait. The Retry-After header says the same.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? RetryAfterSeconds { get; init; }

    public static ApiError Of(int statusCode, string message, string? reference = null, int retryAfterSeconds = 0) => new()
    {
        StatusCode = statusCode,
        Message = message,
        Errors = new Dictionary<string, string[]> { [General] = [message] },
        Reference = reference,
        RetryAfterSeconds = retryAfterSeconds > 0 ? retryAfterSeconds : null
    };

    public static ApiError Of(int statusCode, IReadOnlyCollection<ValidationFailure> failures) => new()
    {
        StatusCode = statusCode,
        Message = failures.FirstOrDefault()?.ErrorMessage ?? "",
        Errors = failures
            .GroupBy(f => FieldName(f.PropertyName), f => f.ErrorMessage)
            .ToDictionary(g => g.Key, g => g.Distinct().ToArray())
    };

    /// <summary>Writes this error as the whole answer.</summary>
    public Task WriteAsync(HttpContext context, CancellationToken cancellationToken)
    {
        context.Response.StatusCode = StatusCode;
        if (RetryAfterSeconds is { } seconds)
            context.Response.Headers.RetryAfter = seconds.ToString(CultureInfo.InvariantCulture);
        return context.Response.WriteAsJsonAsync(this, cancellationToken);
    }

    /// <summary>"Items[0].ItemReason" is "items[0].itemReason" in the request.</summary>
    private static string FieldName(string? property) =>
        string.IsNullOrEmpty(property)
            ? General
            : string.Join('.', property.Split('.').Select(JsonNamingPolicy.CamelCase.ConvertName));
}
