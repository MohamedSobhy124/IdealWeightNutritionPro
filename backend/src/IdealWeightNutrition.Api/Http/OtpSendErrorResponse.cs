using System.Globalization;
using IdealWeightNutrition.Application.Abstractions;

namespace IdealWeightNutrition.Api.Http;

internal static class OtpSendErrorResponse
{
    /// <summary>
    /// Writes a 429 (cooldown / hourly cap) or 503 (email not sent) response with a Retry-After header.
    /// Endpoints catch <see cref="OtpSendException"/> and call this so an expected refusal isn't logged
    /// as an unhandled 500 by the exception-handler and request-logging middleware.
    /// </summary>
    public static Task WriteResponseAsync(this OtpSendException exception, HttpContext context, CancellationToken ct)
    {
        context.Response.StatusCode = exception.StatusCode;
        if (exception.RetryAfterSeconds > 0)
            context.Response.Headers.RetryAfter = exception.RetryAfterSeconds.ToString(CultureInfo.InvariantCulture);

        return context.Response.WriteAsJsonAsync(new
        {
            statusCode = exception.StatusCode,
            message = exception.Message,
            errors = new[] { exception.Message },
            retryAfterSeconds = exception.RetryAfterSeconds
        }, ct);
    }
}
