using System.Security.Cryptography;
using IdealWeightNutrition.Application.Abstractions;
using Microsoft.AspNetCore.Diagnostics;

namespace IdealWeightNutrition.Api.Http;

/// <summary>
/// Answers for errors no endpoint handled. The public gets a general sentence and a reference number;
/// the details are in the log under the same number.
/// </summary>
internal static class ApiExceptionHandler
{
    public const string GeneralMessage = "An unexpected error occurred. Please try again later.";

    public static void UseApiExceptionHandler(this IApplicationBuilder app) =>
        app.UseExceptionHandler(branch => branch.Run(HandleAsync));

    private static async Task HandleAsync(HttpContext context)
    {
        var exception = context.Features.Get<IExceptionHandlerFeature>()?.Error;
        switch (exception)
        {
            case OtpSendException otpError:
                // Fallback only: OTP endpoints catch this themselves (see OtpSendErrorResponse).
                await otpError.WriteResponseAsync(context, context.RequestAborted);
                return;
            case BadHttpRequestException badRequest:
                await ApiError.Of(badRequest.StatusCode, ApiEndpoints.Unreadable).WriteAsync(context, context.RequestAborted);
                return;
            case not null when exception.IsForCaller():
                await ApiError.Of(StatusCodes.Status400BadRequest, exception.Message).WriteAsync(context, context.RequestAborted);
                return;
        }

        var reference = NewReference();
        context.RequestServices.GetRequiredService<ILoggerFactory>()
            .CreateLogger("IdealWeightNutrition.Api.Errors")
            .LogError(
                exception,
                "Error reference {Reference}: {Method} {Path}",
                reference, context.Request.Method, context.Request.Path);
        await ApiError.Of(StatusCodes.Status500InternalServerError, GeneralMessage, reference)
            .WriteAsync(context, context.RequestAborted);
    }

    public static string NewReference() => Convert.ToHexString(RandomNumberGenerator.GetBytes(4));
}
