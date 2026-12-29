using System.Text;
using System.Threading.Channels;
using IdealWeightNutrition.Application.Abstractions;
using IdealWeightNutrition.Domain.Identity;
using IdealWeightNutrition.Infrastructure.Options;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;

namespace IdealWeightNutrition.Infrastructure.Services;

/// <summary>
/// Addresses that asked for a new password, waiting for <see cref="Hosted.PasswordResetBackgroundService"/>.
/// The account is looked up there, so the answer takes the same time with and without one.
/// </summary>
internal sealed class PasswordResetQueue
{
    private readonly Channel<string> _waiting = Channel.CreateUnbounded<string>();

    public void Add(string email) => _waiting.Writer.TryWrite(email);

    public IAsyncEnumerable<string> ReadAllAsync(CancellationToken cancellationToken) =>
        _waiting.Reader.ReadAllAsync(cancellationToken);
}

/// <summary>Sends the link for a new password, when the address has an account.</summary>
internal sealed class PasswordResetSender(
    UserManager<ApplicationUser> users,
    IOptions<AppUrlOptions> urls,
    IEmailService emails)
{
    public async Task SendAsync(string email, CancellationToken cancellationToken)
    {
        var user = await users.FindByEmailAsync(email);
        if (user is null)
            return;

        var token = await users.GeneratePasswordResetTokenAsync(user);
        var encoded = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(token));
        var link =
            $"{urls.Value.FrontendBaseUrl.TrimEnd('/')}/auth/reset-password?email={Uri.EscapeDataString(email)}&token={encoded}";
        var body = $"""
            <p>Reset your Ideal Weight Nutrition password:</p>
            <p><a href="{link}">Set a new password</a></p>
            """;
        await emails.SendAsync(email, "Reset your password", body, cancellationToken);
    }
}
