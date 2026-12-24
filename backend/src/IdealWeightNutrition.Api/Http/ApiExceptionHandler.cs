using System.Security.Cryptography;
using IdealWeightNutrition.Application.Abstractions;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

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
        if (exception is OtpSendException otpError)
        {
            // Fallback only: OTP endpoints catch this themselves (see OtpSendErrorResponse).
            await otpError.WriteResponseAsync(context, context.RequestAborted);
            return;
        }

        var forCaller = exception?.IsForCaller() == true;
        var status = forCaller ? StatusCodes.Status400BadRequest : StatusCodes.Status500InternalServerError;
        var problem = new ProblemDetails
        {
            Status = status,
            Title = forCaller ? exception!.Message : GeneralMessage,
            Detail = forCaller ? exception!.Message : null
        };

        if (!forCaller)
        {
            var reference = NewReference();
            problem.Extensions["reference"] = reference;
            context.RequestServices.GetRequiredService<ILoggerFactory>()
                .CreateLogger("IdealWeightNutrition.Api.Errors")
                .LogError(
                    exception,
                    "Error reference {Reference}: {Method} {Path}",
                    reference, context.Request.Method, context.Request.Path);
        }

        context.Response.StatusCode = status;
        await context.Response.WriteAsJsonAsync(
            problem, (System.Text.Json.JsonSerializerOptions?)null, "application/problem+json");
    }

    public static string NewReference() => Convert.ToHexString(RandomNumberGenerator.GetBytes(4));
}
