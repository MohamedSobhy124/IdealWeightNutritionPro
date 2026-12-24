using IdealWeightNutrition.Application.Abstractions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace IdealWeightNutrition.Infrastructure.Services;

/// <summary>
/// Issues a code and emails it. Shared by registration, product checkout and service checkout
/// so all three get the same cooldown, cap and failure handling.
/// </summary>
internal static class OtpMailer
{
    public static async Task SendAsync(
        IOtpService otpService,
        IEmailService emailService,
        ILogger logger,
        string normalizedEmail,
        OtpPurpose purpose,
        string subject,
        Func<string, string> buildBody,
        CancellationToken cancellationToken)
    {
        var issued = await otpService.IssueOtpAsync(normalizedEmail, purpose, cancellationToken);
        if (!issued.Succeeded || issued.Otp is null)
        {
            throw new OtpSendException(
                issued.Message ?? "Please wait before requesting another code.",
                StatusCodes.Status429TooManyRequests,
                issued.RetryAfterSeconds);
        }

        try
        {
            await emailService.SendAsync(normalizedEmail, subject, buildBody(issued.Otp), cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Failed to send {Purpose} verification code to {Email}", purpose, LogMask.Email(normalizedEmail));
            await otpService.DiscardOtpAsync(normalizedEmail, purpose, cancellationToken);
            throw new OtpSendException(
                "We couldn't send the verification code right now. Please try again shortly.",
                StatusCodes.Status503ServiceUnavailable);
        }
    }

    public static string CodeBody(string intro, string otp) => $"""
        <p>{intro}</p>
        <p>Your verification code is:</p>
        <p style="font-size:28px;font-weight:bold;letter-spacing:4px">{otp}</p>
        <p>This code expires in 10 minutes. If you didn't request it, you can ignore this email.</p>
        """;
}
