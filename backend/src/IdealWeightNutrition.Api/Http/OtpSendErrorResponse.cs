using IdealWeightNutrition.Application.Abstractions;

namespace IdealWeightNutrition.Api.Http;

internal static class OtpSendErrorResponse
{
    /// <summary>
    /// Writes a 429 (cooldown / hourly cap) or 503 (email not sent) answer with the time to wait.
    /// Endpoints catch <see cref="OtpSendException"/> and call this so an expected refusal isn't logged
    /// as an unhandled 500 by the exception-handler and request-logging middleware.
    /// </summary>
    public static Task WriteResponseAsync(this OtpSendException exception, HttpContext context, CancellationToken ct) =>
        ApiError.Of(exception.StatusCode, exception.Message, retryAfterSeconds: exception.RetryAfterSeconds)
            .WriteAsync(context, ct);
}
